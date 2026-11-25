// Bug F2 (Session side): a prepaid booking must be consumed by the first check-out, never deducted again.
// Expected: after a check-out deducts a prepaid booking, Session records or reports the consumption (Booking is told to
// complete the reservation / the session keeps ReservationId), and a second session of the same booking pays the normal fee.
// Owner must change: ConfirmCheckOutCommandHandler.cs:150-160 (nguyenhongduy1122-ui; blame 13/11), Booking Reservation.cs:231 is the other half.
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests.BugRepro;

public class F2_PrepaidConsumedOnceTests
{
    private const string Plate = "51H-611.01";
    private readonly Guid _lotId = Guid.NewGuid();
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IPrepaidBookingLookup> _lookup = new();
    private readonly PrepaidBookingInfo _booking = new(Guid.NewGuid(), "RSV-F2", 30_000);

    private ParkingSession ArrangeSession(int minutesParked)
    {
        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(), parkingLotId: _lotId, slotId: Guid.NewGuid(), slotCode: "A01",
            entryLicensePlate: Plate, entryFullImagePath: "p/f.jpg", entryCroppedPlatePath: "p/c.jpg",
            entryConfidence: 95.0, entryAutoAccepted: true, pricing: SessionPricingSnapshot.Default,
            entryTimeUtc: FixedTimeProvider.DaytimeUtc.AddMinutes(-minutesParked));
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        return session;
    }

    private ConfirmCheckOutCommand CheckOut(ParkingSession s) =>
        new(SessionId: s.Id, EntryLicensePlate: Plate, ExitLicensePlate: Plate, AssignedSlot: "A01", Confidence: 95,
            TotalFeeVnd: null, FullImageBytes: null, FullImageContentType: null, CroppedPlateDataUrl: null,
            ParkingLotId: _lotId, CallerRole: "Staff", FeeOverrideReason: null, ExitTicketCode: s.SessionCode);

    private (ConfirmCheckOutCommandHandler Handler, List<Mock> AutoMocks) CreateHandler() =>
        BugReproFactory.Create<ConfirmCheckOutCommandHandler>(
            _sessions.Object, _lookup.Object, FixedTimeProvider.Daytime, NullLogger<ConfirmCheckOutCommandHandler>.Instance);

    private static Guid? SessionReservationId(ParkingSession s) =>
        s.GetType().GetProperty("ReservationId")?.GetValue(s) as Guid?;

    [Fact]
    public async Task Handle_WhenCheckOutDeductsPrepaidBooking_ShouldRecordConsumptionOrCompleteReservation()
    {
        // Arrange
        var first = ArrangeSession(60);
        _lookup.Setup(l => l.FindForStayAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(_booking);
        var (handler, autoMocks) = CreateHandler();

        // Act
        var result = await handler.Handle(CheckOut(first), CancellationToken.None);

        // Assert
        result.TotalFeeVnd.Should().Be(0, "the first check-out is covered by the prepaid booking");
        var recorded = SessionReservationId(first) == _booking.ReservationId
            || BugReproFactory.AnyCallCarries(autoMocks.Append(_lookup), _booking.ReservationId);
        recorded.Should().BeTrue("F2: nothing marks the booking as used, so every later check-out deducts it again");
    }

    [Fact]
    public async Task Handle_WhenSecondSessionOfSameBooking_ShouldChargeNormalFee()
    {
        // Arrange
        var first = ArrangeSession(60);
        var second = ArrangeSession(60);
        var (handler, autoMocks) = CreateHandler();
        // Models Booking after it was told to complete: the lookup stops returning a booking that was already consumed.
        _lookup.Setup(l => l.FindForStayAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
                SessionReservationId(first) == _booking.ReservationId || BugReproFactory.AnyCallCarries(autoMocks.Append(_lookup), _booking.ReservationId)
                    ? null
                    : _booking);

        // Act
        await handler.Handle(CheckOut(first), CancellationToken.None);
        var result = await handler.Handle(CheckOut(second), CancellationToken.None);

        // Assert
        result.TotalFeeVnd.Should().Be(30_000, "F2: the prepaid amount was already used by the first check-out");
    }
}
