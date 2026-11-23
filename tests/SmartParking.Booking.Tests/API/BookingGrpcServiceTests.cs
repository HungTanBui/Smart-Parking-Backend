using FluentAssertions;
using Grpc.Core;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.API.Grpc;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetBookingForGrpc;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Booking.Tests.API;

public class BookingGrpcServiceTests
{
    private readonly Mock<IReservationRepository> _repoMock = new();
    private readonly Mock<ISender> _senderMock = new();
    private readonly BookingGrpcService _service;

    public BookingGrpcServiceTests()
    {
        var getBookingHandler = new GetBookingForGrpcHandler(_repoMock.Object);
        var checkActiveHandler = new CheckActiveBookingForCheckInHandler(_repoMock.Object);
        var liveSlotsHandler = new GetLotLiveSlotBookingsForGrpcHandler(_repoMock.Object);
        var orderRefsHandler = new GetLotOrderReferencesForGrpcHandler(_repoMock.Object);

        _senderMock
            .Setup(s => s.Send(It.IsAny<GetBookingForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetBookingForGrpcQuery q, CancellationToken ct) => getBookingHandler.Handle(q, ct));
        _senderMock
            .Setup(s => s.Send(It.IsAny<CheckActiveBookingForCheckInQuery>(), It.IsAny<CancellationToken>()))
            .Returns((CheckActiveBookingForCheckInQuery q, CancellationToken ct) => checkActiveHandler.Handle(q, ct));
        _senderMock
            .Setup(s => s.Send(It.IsAny<GetLotLiveSlotBookingsForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetLotLiveSlotBookingsForGrpcQuery q, CancellationToken ct) => liveSlotsHandler.Handle(q, ct));
        _senderMock
            .Setup(s => s.Send(It.IsAny<GetLotOrderReferencesForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetLotOrderReferencesForGrpcQuery q, CancellationToken ct) => orderRefsHandler.Handle(q, ct));

        _service = new BookingGrpcService(
            _senderMock.Object,
            NullLogger<BookingGrpcService>.Instance);
    }

    [Fact]
    public async Task GetBookingById_WhenNotFound_ShouldReturnExistsFalse()
    {
        _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Reservation?)null);

        var response = await _service.GetBookingById(
            new GetBookingRequest { ReservationId = Guid.NewGuid().ToString() },
            TestServerCallContext.Create());

        response.Exists.Should().BeFalse();
    }

    [Fact]
    public async Task GetBookingById_WhenExists_ShouldReturnDetails()
    {
        var resId = Guid.NewGuid();
        var entity = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            Guid.NewGuid(), "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        _repoMock.Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>())).ReturnsAsync(entity);

        var response = await _service.GetBookingById(
            new GetBookingRequest { ReservationId = resId.ToString() },
            TestServerCallContext.Create());

        response.Exists.Should().BeTrue();
        response.SlotCode.Should().Be("A-01");
        response.PlateNumber.Should().Be("51A-12345");
        response.TotalAmount.Should().Be(50_000);
    }

    [Fact]
    public async Task ConfirmBooking_WhenCalled_ShouldDispatchConfirmCommand()
    {
        var resId = Guid.NewGuid();
        _senderMock.Setup(s => s.Send(It.IsAny<ConfirmReservationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SmartParking.Booking.Application.DTOs.ReservationDto)null!);

        var response = await _service.ConfirmBooking(
            new ConfirmBookingRequest { ReservationId = resId.ToString(), PaymentTransactionId = Guid.NewGuid().ToString() },
            TestServerCallContext.Create());

        response.Success.Should().BeTrue();
        _senderMock.Verify(s => s.Send(It.Is<ConfirmReservationCommand>(c => c.ReservationId == resId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CheckActiveBookingForCheckIn_ShouldIncludeBookingType()
    {
        var lotId = Guid.NewGuid();
        var entity = Reservation.CreatePending(
            lotId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "M-01",
            Guid.NewGuid(), "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(-10), DateTime.UtcNow.AddMonths(1), 1_600_000,
            bookingType: BookingType.Monthly);
        entity.MarkAsConfirmed();

        _repoMock.Setup(r => r.GetActiveConfirmedForPlateAsync(
                "51A-123.45", lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(entity);

        var response = await _service.CheckActiveBookingForCheckIn(
            new CheckActiveBookingRequest { PlateNumber = "51A-123.45", ParkingLotId = lotId.ToString() },
            TestServerCallContext.Create());

        response.HasActiveBooking.Should().BeTrue();
        response.BookingType.Should().Be("Monthly");
        response.SlotCode.Should().Be("M-01");
    }

    [Fact]
    public async Task GetLotLiveSlotBookings_ShouldReturnMappedSnapshots()
    {
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var entity = Reservation.CreatePending(
            lotId, Guid.NewGuid(), Guid.NewGuid(), slotId, "A-02",
            Guid.NewGuid(), "51A-99999", "car4",
            now.AddHours(2), now.AddHours(4), 60_000);
        entity.MarkAsConfirmed();

        _repoMock.Setup(r => r.GetLiveSlotBookingsByLotAsync(lotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([entity]);

        var response = await _service.GetLotLiveSlotBookings(
            new GetLotLiveSlotBookingsRequest { ParkingLotId = lotId.ToString(), AsOfUtc = now.ToString("O") },
            TestServerCallContext.Create());

        response.Bookings.Should().HaveCount(1);
        response.Bookings[0].SlotId.Should().Be(slotId.ToString());
        response.Bookings[0].Status.Should().Be("Confirmed");
    }

    [Fact]
    public async Task GetLotOrderReferences_ShouldReturnReservationAndSubscriptionMetadata()
    {
        var lotId = Guid.NewGuid();
        var hourlyResId = Guid.NewGuid();
        var monthlyResId = Guid.NewGuid();
        var renewalOrderId = Guid.NewGuid();

        var subRepoMock = new Mock<IMonthlySubscriptionRepository>();
        var handlerWithSub = new GetLotOrderReferencesForGrpcHandler(_repoMock.Object, subRepoMock.Object);
        _senderMock
            .Setup(s => s.Send(It.IsAny<GetLotOrderReferencesForGrpcQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetLotOrderReferencesForGrpcQuery q, CancellationToken ct) => handlerWithSub.Handle(q, ct));

        _repoMock.Setup(r => r.GetReservationReferenceMetadataByLotAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new LotReservationReferenceMetadata(hourlyResId, "51A-123.45", "ev", BookingType.Hourly),
                new LotReservationReferenceMetadata(monthlyResId, "51H-999.00", "hybrid", BookingType.Monthly),
            ]);

        subRepoMock.Setup(s => s.GetLotOrderReferenceMetadataAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new LotSubscriptionReferenceMetadata(renewalOrderId, "30K-555.11", "gas/oil", SubscriptionOrderType.Renewal),
            ]);

        var response = await _service.GetLotOrderReferences(
            new GetLotOrderReferencesRequest { ParkingLotId = lotId.ToString() },
            TestServerCallContext.Create());

        response.ReferenceIds.Should().BeEquivalentTo([hourlyResId.ToString(), monthlyResId.ToString(), renewalOrderId.ToString()]);
        response.Items.Should().HaveCount(3);
        response.Items.Should().Contain(i =>
            i.ReferenceId == hourlyResId.ToString()
            && i.PlateNumber == "51A-123.45"
            && i.VehicleType == "ev"
            && i.TransactionType == "HourlyBooking");
        response.Items.Should().Contain(i =>
            i.ReferenceId == monthlyResId.ToString()
            && i.PlateNumber == "51H-999.00"
            && i.VehicleType == "hybrid"
            && i.TransactionType == "MonthlyBooking");
        response.Items.Should().Contain(i =>
            i.ReferenceId == renewalOrderId.ToString()
            && i.PlateNumber == "30K-555.11"
            && i.VehicleType == "gas/oil"
            && i.TransactionType == "MonthlyRenewal");
    }
}

public class TestServerCallContext : ServerCallContext
{
    public static TestServerCallContext Create() => new();

    protected override string MethodCore => "TestMethod";
    protected override string HostCore => "localhost";
    protected override string PeerCore => "127.0.0.1";
    protected override DateTime DeadlineCore => DateTime.MaxValue;
    protected override Metadata RequestHeadersCore => new();
    protected override CancellationToken CancellationTokenCore => CancellationToken.None;
    protected override Metadata ResponseTrailersCore => new();
    protected override Status StatusCore { get; set; }
    protected override WriteOptions? WriteOptionsCore { get; set; }
    protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());
    protected override IDictionary<object, object> UserStateCore => new Dictionary<object, object>();
    protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotImplementedException();
    protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
}
