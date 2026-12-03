using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// A booking paid in full at reservation time must be deducted at check-out instead of being charged again.
/// </summary>
public class ConfirmCheckOutPrepaidTests
{
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<ISessionImageStorage> _images = new();
    private readonly Mock<IParkingLotGrpcGateway> _parkingLot = new();
    private readonly Mock<INotificationSender> _notifications = new();
    private readonly Mock<IPrepaidBookingLookup> _prepaid = new();
    private readonly Guid _lotId = Guid.NewGuid();

    private ConfirmCheckOutCommandHandler CreateHandler(IPrepaidBookingLookup? lookup) =>
        new(
            _sessions.Object,
            _unitOfWork.Object,
            _images.Object,
            _parkingLot.Object,
            _notifications.Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance,
            FixedTimeProvider.Daytime,
            lookup);

    private ParkingSession ArrangeSession(int minutesParked)
    {
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: _lotId,
            slotId: Guid.NewGuid(),
            slotCode: "A01",
            entryLicensePlate: "51H-611.01",
            entryFullImagePath: "sessions/test/entry-full.jpg",
            entryCroppedPlatePath: "sessions/test/entry-plate.jpg",
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-minutesParked));
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        return session;
    }

    /// <summary>Sets up the prepaid booking returned for the test session.</summary>
    /// <param name="session">The active parking session.</param>
    /// <param name="prepaidVnd">The amount paid when booking.</param>
    /// <param name="startTimeUtc">The start of the paid window, if available.</param>
    /// <param name="endTimeUtc">The end of the paid window, if available.</param>
    private void ArrangeBooking(ParkingSession session, long prepaidVnd, DateTime? startTimeUtc = null, DateTime? endTimeUtc = null) =>
        _prepaid
            .Setup(p => p.FindForStayAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(Guid.NewGuid(), "RSV-TEST", prepaidVnd,
                StartTimeUtc: startTimeUtc, EndTimeUtc: endTimeUtc));

    private ConfirmCheckOutCommand CheckOut(ParkingSession session, long? fee = null, string? role = "Staff", string? reason = null) =>
        new(
            SessionId: session.Id,
            EntryLicensePlate: "51H-611.01",
            ExitLicensePlate: "51H-611.01",
            AssignedSlot: "A01",
            Confidence: 95,
            TotalFeeVnd: fee,
            FullImageBytes: null,
            FullImageContentType: null,
            CroppedPlateDataUrl: null,
            ParkingLotId: _lotId,
            CallerRole: role,
            FeeOverrideReason: reason,
            ExitTicketCode: session.SessionCode);

    [Fact]
    public async Task OnTime_PrepaidCoversFee_ChargesNothingAndExplainsWhy()
    {
        var session = ArrangeSession(60); // default tariff: first 90 min = 30,000
        ArrangeBooking(session, 30_000);

        var result = await CreateHandler(_prepaid.Object).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(0);
        session.Notes.Should().Contain("Đã trừ").And.Contain("RSV-TEST");
    }

    [Fact]
    public async Task PrepaidMoreThanFee_NeverGoesNegative()
    {
        var session = ArrangeSession(60);
        ArrangeBooking(session, 50_000);

        var result = await CreateHandler(_prepaid.Object).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(0);
    }

    /// <summary>Verifies that the paid window covers an on-time stay even when the gate tariff is higher.</summary>
    /// <returns>The asynchronous test task.</returns>
    [Fact]
    public async Task OnTime_PrepaidWindowCoversStay_WhenGateTariffIsHigher()
    {
        var session = ArrangeSession(60);
        ArrangeBooking(session, 20_000, session.EntryTimeUtc, FixedTimeProvider.DaytimeUtc);

        var result = await CreateHandler(_prepaid.Object).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(0);
        session.Notes.Should().Contain("RSV-TEST");
    }

    [Fact]
    public async Task Overstay_ChargesOnlyTheDifference()
    {
        var session = ArrangeSession(150); // 30,000 first 90 min + 1 hour x 10,000 = 40,000
        ArrangeBooking(session, 30_000);

        var result = await CreateHandler(_prepaid.Object).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(10_000);
    }

    [Fact]
    public async Task NoBooking_ChargesFullFee()
    {
        var session = ArrangeSession(60);
        _prepaid
            .Setup(p => p.FindAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PrepaidBookingInfo?)null);

        var result = await CreateHandler(_prepaid.Object).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(30_000);
        session.Notes.Should().BeNull();
    }

    [Fact]
    public async Task ManagerOverride_IsKeptAndBookingIsNotDeducted()
    {
        var session = ArrangeSession(60);
        ArrangeBooking(session, 30_000);

        var result = await CreateHandler(_prepaid.Object)
            .Handle(CheckOut(session, fee: 15_000, role: "Manager", reason: "Khách khiếu nại"), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(15_000);
        // Looked up once at the exit only to tell a monthly pass from a walk-in; nothing is deducted or completed.
        _prepaid.Verify(
            p => p.FindForStayAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _prepaid.Verify(p => p.CompleteReservationAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WithinGracePeriod_NothingToDeduct_AndNoNote()
    {
        var session = ArrangeSession(5);
        ArrangeBooking(session, 30_000);

        var result = await CreateHandler(_prepaid.Object).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(0);
        session.Notes.Should().BeNull();
        // Looked up once at the exit only to tell a monthly pass from a walk-in; nothing is deducted or completed.
        _prepaid.Verify(
            p => p.FindForStayAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
            Times.Once);
        _prepaid.Verify(p => p.CompleteReservationAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WithoutLookup_BehavesAsBefore()
    {
        var session = ArrangeSession(60);

        var result = await CreateHandler(null).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(30_000);
    }

    [Theory]
    [InlineData(40_000, 30_000, 10_000)]
    [InlineData(30_000, 30_000, 0)]
    [InlineData(20_000, 30_000, 0)]
    [InlineData(40_000, 0, 40_000)]
    public void Remaining_IsFeeMinusPrepaidButNeverNegative(long fee, long prepaid, long expected) =>
        PrepaidBookingFee.Remaining(fee, new PrepaidBookingInfo(Guid.NewGuid(), "RSV", prepaid)).Should().Be(expected);

    [Fact]
    public void Remaining_UnpaidExtension_BillsExtendedTimeInsteadOfFree()
    {
        var start = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
        // Booked 08-09 (paid 10k), extended to 15:00 with pay-at-exit; car leaves at 14:00 (40k by the clock).
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RSV", 10_000,
            StartTimeUtc: start, EndTimeUtc: start.AddHours(7), PaidEndTimeUtc: start.AddHours(1));

        PrepaidBookingFee.Remaining(40_000, booking, start, start.AddHours(6)).Should().Be(30_000);
    }

    [Fact]
    public void Remaining_AllExtensionsPaid_StayInsideWindowIsFree()
    {
        var start = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RSV", 40_000,
            StartTimeUtc: start, EndTimeUtc: start.AddHours(7));

        PrepaidBookingFee.Remaining(45_000, booking, start, start.AddHours(6)).Should().Be(0);
    }
    [Fact]
    public async Task OverlappingBooking_LinksCreditsAndCompletes()
    {
        var session = ArrangeSession(150);
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RSV", 30_000, StartTimeUtc: session.EntryTimeUtc.AddHours(1), EndTimeUtc: FixedTimeProvider.DaytimeUtc.AddHours(1));
        _prepaid.Setup(p => p.FindForStayAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, FixedTimeProvider.DaytimeUtc, It.IsAny<CancellationToken>())).ReturnsAsync(booking);

        var result = await CreateHandler(_prepaid.Object).Handle(CheckOut(session), CancellationToken.None);

        // Entered an hour before the paid window: the whole stay (40,000) minus the 30,000 prepaid.
        result.TotalFeeVnd.Should().Be(10_000);
        session.ReservationId.Should().Be(booking.ReservationId);
        _prepaid.Verify(p => p.CompleteReservationAsync(booking.ReservationId, session.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AlreadyLinkedBooking_IsNotCreditedAgain()
    {
        var session = ArrangeSession(60);
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RSV", 30_000);
        _prepaid.Setup(p => p.FindForStayAsync(It.IsAny<string>(), _lotId, session.EntryTimeUtc, It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(booking);
        _sessions.Setup(r => r.ExistsByReservationIdAsync(booking.ReservationId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await CreateHandler(_prepaid.Object).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(30_000);
        session.ReservationId.Should().BeNull();
        _prepaid.Verify(p => p.CompleteReservationAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task LinkedSession_UsesEntryLookup()
    {
        var session = ArrangeSession(60);
        var booking = new PrepaidBookingInfo(Guid.NewGuid(), "RSV", 30_000);
        session.LinkReservation(booking.ReservationId);
        _prepaid.Setup(p => p.FindAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<CancellationToken>())).ReturnsAsync(booking);
        await CreateHandler(_prepaid.Object).Handle(CheckOut(session), CancellationToken.None);
        _prepaid.Verify(p => p.FindAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<CancellationToken>()), Times.Once);
        _prepaid.Verify(p => p.FindForStayAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void LinkReservation_IgnoresEmptyAndPreservesExistingLink()
    {
        var session = ArrangeSession(60);
        session.LinkReservation(Guid.Empty);
        session.ReservationId.Should().BeNull();
        var id = Guid.NewGuid();
        session.LinkReservation(id);
        session.LinkReservation(Guid.NewGuid());
        session.ReservationId.Should().Be(id);
    }
}
