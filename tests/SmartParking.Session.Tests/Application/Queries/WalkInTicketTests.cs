using FluentAssertions;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionTicket;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Queries;

/// <summary>
/// The walk-in ticket (US-5.5): the ticket shown or printed at the entry, and finding the car by its ticket number at
/// the exit.
/// </summary>
public class WalkInTicketTests
{
    private static readonly DateTime EntryUtc = new(2026, 11, 22, 1, 30, 0, DateTimeKind.Utc); // 08:30 in Vietnam

    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IParkingLotGrpcGateway> _lots = new();
    private readonly Mock<IPrepaidBookingLookup> _bookings = new();
    private readonly Mock<ISessionImageStorage> _images = new();

    private static ParkingSession Session(Guid? reservationId = null) =>
        ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "b-a07",
            entryLicensePlate: "51K-882.99",
            entryFullImagePath: string.Empty,
            entryCroppedPlatePath: null,
            entryConfidence: 96,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            entryTimeUtc: EntryUtc,
            reservationId: reservationId);

    private GetSessionTicketQueryHandler TicketHandler(bool withBookings = true) =>
        new(_sessions.Object, _lots.Object, withBookings ? _bookings.Object : null);

    [Fact]
    public async Task Ticket_OfAWalkIn_HasTheNumber_ShortNumber_Car_Slot_VietnamEntryTime_AndLockedPrices()
    {
        var session = Session();
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _lots.Setup(l => l.GetParkingLotNameAsync(session.ParkingLotId, It.IsAny<CancellationToken>())).ReturnsAsync("Bãi xe ngoài trời B");

        var ticket = await TicketHandler().Handle(new GetSessionTicketQuery(session.Id), default);

        ticket.TicketNumber.Should().Be(session.SessionCode).And.StartWith("SES-20261122-");
        ticket.ShortNumber.Should().Be(session.SessionCode[^6..]);
        ticket.ParkingLotName.Should().Be("Bãi xe ngoài trời B");
        ticket.LicensePlate.Should().Be(session.EntryLicensePlate);
        ticket.SlotCode.Should().Be("B-A07");
        ticket.EntryDate.Should().Be("22-11-2026");
        ticket.EntryTime.Should().Be("08:30:00");
        ticket.TicketType.Should().Be(GetSessionTicketQueryHandler.WalkIn);
        ticket.Status.Should().Be("Active");
        ticket.FirstBlockPriceVnd.Should().Be(SessionPricingSnapshot.Default.FirstBlockPriceVnd);
        ticket.HourlyPriceVnd.Should().Be(SessionPricingSnapshot.Default.HourlyPriceVnd);
        ticket.OvernightFeeVnd.Should().Be(SessionPricingSnapshot.Default.OvernightFeeVnd);
        ticket.FirstBlockMinutes.Should().Be(SessionPricingSnapshot.Default.FirstBlockMinutes);
    }

    [Fact]
    public async Task Ticket_SaysMonthlyPass_OrBooked_WhenTheBookingServiceMatchesThePlate()
    {
        var monthly = Session();
        var booked = Session(Guid.NewGuid());
        _sessions.Setup(r => r.GetByIdAsync(monthly.Id, It.IsAny<CancellationToken>())).ReturnsAsync(monthly);
        _sessions.Setup(r => r.GetByIdAsync(booked.Id, It.IsAny<CancellationToken>())).ReturnsAsync(booked);
        _bookings.Setup(b => b.FindAsync(monthly.EntryLicensePlate, monthly.ParkingLotId, EntryUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(Guid.NewGuid(), "RES-M", 0, BookingType: "Monthly"));
        _bookings.Setup(b => b.FindAsync(booked.EntryLicensePlate, booked.ParkingLotId, EntryUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(booked.ReservationId!.Value, "RES-H", 30_000));

        (await TicketHandler().Handle(new GetSessionTicketQuery(monthly.Id), default)).TicketType.Should().Be("Vé tháng");
        (await TicketHandler().Handle(new GetSessionTicketQuery(booked.Id), default)).TicketType.Should().Be("Đặt trước");
    }

    [Fact]
    public async Task Ticket_IsStillIssued_WithoutTheLotName_OrTheBookingService()
    {
        var booked = Session(Guid.NewGuid());
        _sessions.Setup(r => r.GetByIdAsync(booked.Id, It.IsAny<CancellationToken>())).ReturnsAsync(booked);

        var ticket = await TicketHandler(withBookings: false).Handle(new GetSessionTicketQuery(booked.Id), default);

        ticket.ParkingLotName.Should().BeNull();
        ticket.TicketType.Should().Be("Đặt trước", "the session is linked to a reservation even when Booking is down");
    }

    [Fact]
    public async Task Ticket_OfAnUnknownSession_IsNotFound()
    {
        var act = () => TicketHandler().Handle(new GetSessionTicketQuery(Guid.NewGuid()), default);

        (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be("Không tìm thấy vé gửi xe.");
    }

    [Fact]
    public async Task Lookup_ByTicketNumber_FindsTheCar_AndNeverFallsBackToThePlate()
    {
        var session = Session();
        var lotId = session.ParkingLotId;
        _sessions.Setup(r => r.GetActiveByTicketNumberAsync("a1b2c3", lotId, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        var handler = new GetActiveSessionByPlateQueryHandler(_sessions.Object, _images.Object);

        var found = await handler.Handle(new GetActiveSessionByPlateQuery("51K-882.99", null, lotId, "a1b2c3"), default);
        var missing = await handler.Handle(new GetActiveSessionByPlateQuery("51K-882.99", "B-A07", lotId, "zzzzzz"), default);

        found!.Id.Should().Be(session.Id);
        found.SessionCode.Should().Be(session.SessionCode);
        missing.Should().BeNull("a wrong ticket number must not return another car by plate or slot");
        _sessions.Verify(r => r.GetActiveByNormalizedPlateAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Never);
        _sessions.Verify(r => r.GetActiveBySlotCodeAsync(It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(" ses-20261122-a1b2c3 ", "SES-20261122-A1B2C3", false, true)]
    [InlineData("a1 b2 c3", "A1B2C3", true, false)]
    [InlineData("A1B2C", "A1B2C", false, false)]
    [InlineData("A1B2-3", "A1B2-3", false, false)]
    [InlineData("SES-", "SES-", false, false)]
    [InlineData("", "", false, false)]
    [InlineData(null, "", false, false)]
    public void TicketNumber_AcceptsTheWholeCodeOrItsLastSixCharacters(string? typed, string normalized, bool isShort, bool isFull)
    {
        var clean = SessionTicketNumber.Normalize(typed);

        clean.Should().Be(normalized);
        SessionTicketNumber.IsShort(clean).Should().Be(isShort);
        SessionTicketNumber.IsFull(clean).Should().Be(isFull);
    }
}
