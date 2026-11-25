using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.API.Grpc;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.Features.Reservations.Commands.CompleteReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetBookingForGrpc;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationById;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Infrastructure.GrpcClients;
using SmartParking.Booking.Persistence.Context;
using SmartParking.Booking.Persistence.Repositories;
using SmartParking.Booking.Tests.API;
using SmartParking.Shared.Grpc.Booking;
using SmartParking.Shared.Grpc.Identity;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// US-5.1: the gate matches a plate with the lot's bookings and monthly passes, learns why a plate has none it can
/// use, and a monthly pass is never used up by a stay.
/// </summary>
public class EntryBookingCheckTests
{
    private static readonly Guid Lot = Guid.NewGuid();
    private static readonly Guid OtherLot = Guid.NewGuid();
    // 19 Nov 2026, 10:00 in Vietnam
    private static readonly DateTime Now = new(2026, 11, 19, 3, 0, 0, DateTimeKind.Utc);
    private readonly Mock<IReservationRepository> _repo = new();

    /// <summary>
    /// A booking of plate 51H-611.01.
    /// </summary>
    /// <param name="lot">Its lot.</param>
    /// <param name="start">Start (UTC).</param>
    /// <param name="end">End (UTC).</param>
    /// <param name="status">State to bring it to.</param>
    /// <param name="type">Hourly or monthly.</param>
    /// <returns>The booking.</returns>
    private static Reservation Booking(Guid lot, DateTime start, DateTime end, ReservationStatus status = ReservationStatus.Confirmed,
        BookingType type = BookingType.Hourly)
    {
        var r = Reservation.CreatePending(lot, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", Guid.NewGuid(), "51H-611.01", "car4",
            start, end, 50_000, bookingType: type, parkingLotName: lot == OtherLot ? "Bãi xe nhiều tầng A" : "Bãi xe ngầm C");
        if (status is ReservationStatus.Confirmed or ReservationStatus.Completed)
        {
            r.MarkAsConfirmed();
        }

        if (status == ReservationStatus.Completed)
        {
            r.MarkAsCompleted();
        }

        if (status == ReservationStatus.Expired)
        {
            r.MarkAsExpired();
        }

        return r;
    }

    /// <summary>
    /// Asks the handler with the plate's bookings near now.
    /// </summary>
    /// <param name="near">The bookings the repository returns.</param>
    /// <returns>The reason.</returns>
    private async Task<NoBookingReasonDto> ExplainAsync(params Reservation[] near)
    {
        _repo.Setup(r => r.GetNearForPlateAsync("51H-611.01", Now.AddDays(-7), Now.AddDays(1), It.IsAny<CancellationToken>()))
            .ReturnsAsync(near);
        return await new ExplainNoBookingForEntryHandler(_repo.Object).Handle(new ExplainNoBookingForEntryQuery("51H-611.01", Lot, Now), default);
    }

    [Fact]
    public async Task Explain_ABookingHereThatStartsLater_IsTooEarly_InVietnamTime()
    {
        var later = Booking(Lot, Now.AddHours(2), Now.AddHours(4));

        var reason = await ExplainAsync(later);

        reason.Reason.Should().Be("TOO_EARLY");
        reason.Message.Should().Be($"Đặt chỗ {later.ReservationCode} bắt đầu lúc 12:00 19/11/2026; xe chỉ được vào sớm tối đa 15 phút.");
        reason.ReservationId.Should().Be(later.Id);
        reason.SlotCode.Should().Be("A-01");
        reason.BookingType.Should().Be("Hourly");
    }

    [Fact]
    public async Task Explain_NamesAnUnpaidBooking_AUsedOne_AndAnEndedHourlyOrMonthlyOne()
    {
        var unpaid = Booking(Lot, Now, Now.AddHours(2), ReservationStatus.Pending);
        var used = Booking(Lot, Now.AddHours(-1), Now.AddHours(1), ReservationStatus.Completed);
        var ended = Booking(Lot, Now.AddHours(-5), Now.AddHours(-2));
        var pass = Booking(Lot, Now.AddMonths(-1).AddDays(-1), Now.AddDays(-1), type: BookingType.Monthly);

        (await ExplainAsync(unpaid)).Should().Be(new NoBookingReasonDto("NOT_PAID", $"Đặt chỗ {unpaid.ReservationCode} chưa được thanh toán."));
        (await ExplainAsync(used)).Should().Be(new NoBookingReasonDto("USED", $"Đặt chỗ {used.ReservationCode} đã dùng cho một lượt gửi trước đó."));
        (await ExplainAsync(ended)).Should().Be(new NoBookingReasonDto("ENDED", $"Đặt chỗ {ended.ReservationCode} đã hết giờ lúc 08:00 19/11/2026."));
        (await ExplainAsync(pass)).Should().Be(new NoBookingReasonDto("ENDED", $"Vé tháng {pass.ReservationCode} đã hết hạn lúc 10:00 18/11/2026."));
    }

    [Fact]
    public async Task Explain_ABookingRunningAtAnotherLot_NamesThatLot_AfterThisLotsReasons()
    {
        var elsewhere = Booking(OtherLot, Now.AddHours(-1), Now.AddHours(2), type: BookingType.Monthly);
        var laterHere = Booking(Lot, Now.AddHours(3), Now.AddHours(4));

        (await ExplainAsync(elsewhere)).Should().Be(new NoBookingReasonDto("OTHER_LOT",
            $"Xe có vé tháng {elsewhere.ReservationCode} ở Bãi xe nhiều tầng A, không phải bãi này."));
        (await ExplainAsync(elsewhere, laterHere)).Reason.Should().Be("TOO_EARLY");
    }

    [Fact]
    public async Task Explain_NoBookingNearNow_OrNoPlate_IsAPlainWalkIn()
    {
        (await ExplainAsync()).Should().Be(NoBookingReasonDto.None);
        (await new ExplainNoBookingForEntryHandler(_repo.Object).Handle(new ExplainNoBookingForEntryQuery(" ", Lot), default))
            .Should().Be(NoBookingReasonDto.None);
    }

    [Fact]
    public async Task CompleteReservation_LeavesAMonthlyPassInForce_ButCompletesAnEndedOne()
    {
        var slots = new Mock<IParkingSlotGateway>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var inForce = Booking(Lot, DateTime.UtcNow.AddDays(-3), DateTime.UtcNow.AddDays(27), type: BookingType.Monthly);
        var ended = Booking(Lot, DateTime.UtcNow.AddMonths(-1).AddHours(-2), DateTime.UtcNow.AddHours(-1), type: BookingType.Monthly);
        _repo.Setup(r => r.GetByIdAsync(inForce.Id, It.IsAny<CancellationToken>())).ReturnsAsync(inForce);
        _repo.Setup(r => r.GetByIdAsync(ended.Id, It.IsAny<CancellationToken>())).ReturnsAsync(ended);
        var handler = new CompleteReservationCommandHandler(_repo.Object, slots.Object, unitOfWork.Object);

        (await handler.Handle(new CompleteReservationCommand(inForce.Id), default)).Should().BeTrue();
        (await handler.Handle(new CompleteReservationCommand(ended.Id), default)).Should().BeTrue();

        inForce.Status.Should().Be(ReservationStatus.Confirmed);
        ended.Status.Should().Be(ReservationStatus.Completed);
        slots.Verify(s => s.ReleaseSlotHoldAsync(inForce.SlotId, inForce.Id, It.IsAny<CancellationToken>()), Times.Never);
        slots.Verify(s => s.ReleaseSlotHoldAsync(ended.SlotId, ended.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Grpc_TellsTheBookingType_AndExplainsAMissingBooking()
    {
        var sender = new Mock<ISender>();
        var pass = Booking(Lot, Now.AddDays(-1), Now.AddDays(29), type: BookingType.Monthly);
        _repo.Setup(r => r.GetActiveConfirmedForPlateAsync("51H-611.01", Lot, Now, It.IsAny<CancellationToken>())).ReturnsAsync(pass);
        sender.Setup(s => s.Send(It.IsAny<CheckActiveBookingForCheckInQuery>(), It.IsAny<CancellationToken>()))
            .Returns((CheckActiveBookingForCheckInQuery q, CancellationToken ct) => new CheckActiveBookingForCheckInHandler(_repo.Object).Handle(q, ct));
        sender.Setup(s => s.Send(It.IsAny<ExplainNoBookingForEntryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new NoBookingReasonDto("TOO_EARLY", "Đặt chỗ X bắt đầu lúc 12:00 19/11/2026."));
        var service = new BookingGrpcService(sender.Object, NullLogger<BookingGrpcService>.Instance);
        var request = new CheckActiveBookingRequest { PlateNumber = "51H-611.01", ParkingLotId = Lot.ToString(), AtUtc = Now.ToString("o") };

        var found = await service.CheckActiveBookingForCheckIn(request, TestServerCallContext.Create());
        var explained = await service.ExplainNoBookingForEntry(request, TestServerCallContext.Create());
        var invalid = await service.ExplainNoBookingForEntry(new CheckActiveBookingRequest { PlateNumber = "51H", ParkingLotId = "x" }, TestServerCallContext.Create());

        found.BookingType.Should().Be("Monthly");
        found.SlotCode.Should().Be("A-01");
        explained.Reason.Should().Be("TOO_EARLY");
        explained.Message.Should().StartWith("Đặt chỗ X");
        invalid.Reason.Should().BeEmpty();
        sender.Verify(s => s.Send(It.Is<ExplainNoBookingForEntryQuery>(q => q.ParkingLotId == Lot && q.AtUtc == Now), It.IsAny<CancellationToken>()), Times.Once);
    }
    [Fact]
    public async Task GetReservationById_AttachesCustomerContact_ForStaffAndOwner()
    {
        var reservation = Booking(Lot, Now.AddHours(1), Now.AddHours(3));
        _repo.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        var slots = new Mock<IParkingSlotGateway>();
        var staffId = Guid.NewGuid();
        slots.Setup(s => s.IsStaffOnDutyAsync(staffId, Lot, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var identity = new Mock<IdentityGrpc.IdentityGrpcClient>();
        identity.Setup(c => c.GetUserByIdAsync(
                It.Is<GetUserByIdRequest>(req => req.UserId == reservation.UserId.ToString()),
                It.IsAny<Grpc.Core.Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new Grpc.Core.AsyncUnaryCall<GetUserByIdResponse>(
                Task.FromResult(new GetUserByIdResponse
                {
                    UserId = reservation.UserId.ToString(),
                    FullName = "Nguyễn Văn Khách",
                    PhoneNumber = "0909123456",
                    Email = "khach@example.com",
                }),
                Task.FromResult(new Grpc.Core.Metadata()),
                () => Grpc.Core.Status.DefaultSuccess,
                () => new Grpc.Core.Metadata(),
                () => { }));

        var profileClient = new IdentityCustomerProfileGrpcClient(identity.Object, NullLogger<IdentityCustomerProfileGrpcClient>.Instance);
        var handler = new GetReservationByIdQueryHandler(_repo.Object, new LotAccess(slots.Object), profileClient);

        var dto = await handler.Handle(new GetReservationByIdQuery(reservation.Id, new LotCaller(staffId, false, false, true)), default);

        dto.CustomerName.Should().Be("Nguyễn Văn Khách");
        dto.CustomerPhone.Should().Be("0909123456");
        dto.CustomerEmail.Should().Be("khach@example.com");
    }

    [Fact]
    public async Task StayOverlap_ReturnsConfirmedBooking_WhenEntryHasNoMatch()
    {
        var booking = Booking(Lot, Now.AddHours(1), Now.AddHours(2));
        _repo.Setup(r => r.GetConfirmedOverlappingForPlateAsync("51H-611.01", Lot, Now, Now.AddHours(2), It.IsAny<CancellationToken>())).ReturnsAsync(booking);
        var handler = new CheckActiveBookingForCheckInHandler(_repo.Object);
        var result = await handler.Handle(new CheckActiveBookingForCheckInQuery("51H-611.01", Lot, Now, Now.AddHours(2)), default);
        result!.ReservationId.Should().Be(booking.Id);
    }

    [Fact]
    public async Task BookingOpenAtEntry_DoesNotSearchForOverlap()
    {
        var booking = Booking(Lot, Now, Now.AddHours(1));
        _repo.Setup(r => r.GetActiveConfirmedForPlateAsync("51H-611.01", Lot, Now, It.IsAny<CancellationToken>())).ReturnsAsync(booking);
        var result = await new CheckActiveBookingForCheckInHandler(_repo.Object)
            .Handle(new CheckActiveBookingForCheckInQuery("51H-611.01", Lot, Now, Now.AddHours(2)), default);
        result!.ReservationId.Should().Be(booking.Id);
        _repo.Verify(r => r.GetConfirmedOverlappingForPlateAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task NoStayEnd_DoesNotSearchForOverlap()
    {
        var handler = new CheckActiveBookingForCheckInHandler(_repo.Object);
        var result = await handler.Handle(new CheckActiveBookingForCheckInQuery("51H-611.01", Lot, Now), default);
        result.Should().BeNull();
        _repo.Verify(r => r.GetConfirmedOverlappingForPlateAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}

/// <summary>Reads a plate's bookings around a time from SQL Server (LocalDB), like the other repository tests.</summary>
public class NearBookingsRepositoryTests : IAsyncLifetime
{
    private const string ConnectionString =
        @"Server=(localdb)\MSSQLLocalDB;Database=SmartParking_Booking_NearPlateTests;Trusted_Connection=True;TrustServerCertificate=true;";

    private static BookingDbContext NewContext() =>
        new(new DbContextOptionsBuilder<BookingDbContext>().UseSqlServer(ConnectionString).Options);

    /// <inheritdoc/>
    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
    }

    /// <inheritdoc/>
    public async Task DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task GetNearForPlate_MatchesThePlateWithoutSeparators_AtAnyLot_AndSkipsCancelledAndOutOfRange()
    {
        var at = new DateTime(2026, 11, 19, 3, 0, 0, DateTimeKind.Utc);
        Reservation Make(string plate, DateTime start, DateTime end) => Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", Guid.NewGuid(), plate, "car4", start, end, 1);
        var here = Make("51H-611.01", at.AddHours(-1), at.AddHours(1));
        var elsewhere = Make("51h61101", at.AddDays(-2), at.AddDays(28));
        var cancelled = Make("51H-611.01", at, at.AddHours(2));
        cancelled.MarkAsCancelled();
        var longAgo = Make("51H-611.01", at.AddDays(-20), at.AddDays(-19));
        var otherPlate = Make("51H-611.02", at, at.AddHours(1));
        await using (var db = NewContext())
        {
            db.Reservations.AddRange(here, elsewhere, cancelled, longAgo, otherPlate);
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
        {
            var near = await new ReservationRepository(db).GetNearForPlateAsync("51H 611.01", at.AddDays(-7), at.AddDays(1));

            near.Select(r => r.Id).Should().Equal(elsewhere.Id, here.Id);
        }
    }
    [Fact]
    public async Task Overlap_FiltersLotStatusAndPlate_AndReturnsEarliest()
    {
        var lot = Guid.NewGuid();
        var at = new DateTime(2026, 11, 19, 3, 0, 0, DateTimeKind.Utc);
        Reservation Make(Guid parkingLotId, string plate, DateTime start, DateTime end) => Reservation.CreatePending(parkingLotId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", Guid.NewGuid(), plate, "car4", start, end, 1);
        var earliest = Make(lot, "51H-611.01", at.AddHours(1), at.AddHours(2));
        var later = Make(lot, "51H-611.01", at.AddHours(2), at.AddHours(3));
        var otherLot = Make(Guid.NewGuid(), "51H-611.01", at, at.AddHours(1));
        var pending = Make(lot, "51H-611.01", at, at.AddHours(1));
        earliest.MarkAsConfirmed(); later.MarkAsConfirmed(); otherLot.MarkAsConfirmed();
        await using (var db = NewContext())
        {
            db.Reservations.AddRange(earliest, later, otherLot, pending);
            await db.SaveChangesAsync();
        }
        await using (var db = NewContext())
        {
            var found = await new ReservationRepository(db).GetConfirmedOverlappingForPlateAsync("51H 611.01", lot, at, at.AddHours(3));
            found!.Id.Should().Be(earliest.Id);
            // A car that left before the booking window began did not use it.
            (await new ReservationRepository(db).GetConfirmedOverlappingForPlateAsync("51H-611.01", lot, at, at.AddMinutes(30)))
                .Should().BeNull();
        }
    }
}
