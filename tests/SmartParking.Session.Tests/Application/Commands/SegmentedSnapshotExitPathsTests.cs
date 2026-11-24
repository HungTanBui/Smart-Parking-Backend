using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// Exit paths bill by segments from the stored snapshot: staff check-out, the gate exit estimate, a prepaid booking
/// overstay (contract table: paid 48.000), and old sessions (NULL snapshot) that keep the whole-stay multiplier.
/// </summary>
public class SegmentedSnapshotExitPathsTests
{
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Mock<IPrepaidBookingLookup> _prepaid = new();
    private readonly Guid _lotId = Guid.NewGuid();

    /// <summary>
    /// Builds the check-out handler with the clock frozen at the exit instant.
    /// </summary>
    /// <param name="exitUtc">Exit instant.</param>
    /// <returns>The handler.</returns>
    private ConfirmCheckOutCommandHandler Handler(DateTime exitUtc) =>
        new(_sessions.Object, new Mock<IUnitOfWork>().Object, new Mock<ISessionImageStorage>().Object,
            new Mock<IParkingLotGrpcGateway>().Object, new Mock<INotificationSender>().Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance, new FixedTimeProvider(exitUtc), _prepaid.Object);

    /// <summary>
    /// Opens a session with the snapshot.
    /// </summary>
    /// <param name="snapshot">Pricing snapshot.</param>
    /// <param name="entryUtc">Entry time.</param>
    /// <param name="reservationId">Linked booking, if any.</param>
    /// <returns>The session.</returns>
    private ParkingSession Open(SessionPricingSnapshot snapshot, DateTime entryUtc, Guid? reservationId = null)
    {
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), _lotId, Guid.NewGuid(), "A01", "51H-611.01", "sessions/x/entry.jpg", null, 95, true, snapshot,
            entryTimeUtc: entryUtc, reservationId: reservationId);
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        return session;
    }

    /// <summary>
    /// Builds a staff check-out command.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>The command.</returns>
    private ConfirmCheckOutCommand CheckOut(ParkingSession session) =>
        new(session.Id, "51H-611.01", "51H-611.01", "A01", 95, null, null, null, null, _lotId, CallerRole: "Staff", ExitTicketCode: session.SessionCode);

    /// <summary>Check-out charges the segmented fee (row 1: 47.000) and shows the surcharge and its lines.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ConfirmCheckOut_ChargesSegmentedFee()
    {
        var session = Open(SessionPricingSnapshot.Default with { PeakWindows = [K1], OccupancyMultiplier = 1.0m }, Vn(23, 16, 45));

        var result = await Handler(Vn(23, 18, 45)).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(47_000);
        result.PeakSurchargeVnd.Should().Be(7_000);
        result.PeakLines.Should().ContainSingle().Which.Amount.Should().Be(7_000);
        session.PeakSurchargeVnd.Should().Be(7_000);
    }

    /// <summary>An old session (NULL snapshot) keeps the whole-stay multiplier: 40.000 x 1.2 = 48.000, not 47.000.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ConfirmCheckOut_OldSession_KeepsWholeStayMultiplier()
    {
        var session = Open(SessionPricingSnapshot.Default with { DynamicMultiplier = 1.2m }, Vn(23, 16, 45));

        var result = await Handler(Vn(23, 18, 45)).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(48_000);
        session.PeakWindowsJson.Should().BeNull();
    }

    /// <summary>
    /// Arranges a booked-slot session (K1, occupancy 1.0) that paid 48.000 for 17:00-19:00.
    /// </summary>
    /// <returns>The session.</returns>
    private ParkingSession OpenPrepaid()
    {
        var session = Open(SessionPricingSnapshot.Default with { PeakWindows = [K1], OccupancyMultiplier = 1.0m }, Vn(23, 17, 0), Guid.NewGuid());
        _prepaid.Setup(p => p.FindAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(
                session.ReservationId!.Value, "RSV-1", 48_000, StartTimeUtc: Vn(23, 17, 0), EndTimeUtc: Vn(23, 19, 0), SegmentedPricing: true));
        return session;
    }

    /// <summary>Prepaid booking paid 48.000: leaving inside the window or at 19:30 owes 0, at 19:45 owes 10.000.</summary>
    /// <param name="exitHour">Exit hour (Vietnam).</param>
    /// <param name="exitMinute">Exit minute.</param>
    /// <param name="expectedOwed">Amount collected.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(18, 50, 0)]
    [InlineData(19, 30, 0)]
    [InlineData(19, 45, 10_000)]
    public async Task ConfirmCheckOut_PrepaidOverstay_OwesSegmentedFeeMinusPaid(int exitHour, int exitMinute, long expectedOwed)
    {
        var session = OpenPrepaid();

        var result = await Handler(Vn(23, exitHour, exitMinute)).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(expectedOwed);
    }

    /// <summary>Gate exit: the estimate uses the segments and reports the surcharge and lines of the whole stay.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task RecognizeVehicle_GateExit_ReportsSegmentedEstimate()
    {
        // The gate uses the real clock, so the windows cover every minute of every day and the stay is 30 minutes
        var everyDay = new[] { 1, 2, 3, 4, 5, 6, 7 };
        var allDay = new[] { Window("00:00", "23:59", everyDay, 1.2m), Window("23:59", "00:00", everyDay, 1.2m) };
        var lot = _lotId;
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lot, Guid.NewGuid(), "G-B02", "51K-882.99", "", null, 95, true,
            SessionPricingSnapshot.Default with { PeakWindows = allDay, OccupancyMultiplier = 1.0m, OvernightFeeVnd = 0 },
            entryTimeUtc: DateTime.UtcNow.AddMinutes(-30));
        var vision = new Mock<IVisionPlateRecognizer>();
        vision.Setup(v => v.RecognizePlateAsync(It.IsAny<byte[]>(), "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(true, "51K-882.99", true, 97, "Car", null, null, null, "OK"));
        _sessions.Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", lot, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        var handler = new RecognizeVehicleCommandHandler(
            vision.Object, _sessions.Object, new Mock<IParkingLotGrpcGateway>().Object, new Mock<ISessionImageStorage>().Object, _prepaid.Object);

        var result = await handler.Handle(new RecognizeVehicleCommand([0xFF, 0xD8, 0xFF], "image/jpeg", "checkout", lot), CancellationToken.None);

        result.EstimatedFee.Should().Be(36_000);
        result.PeakSurchargeVnd.Should().Be(6_000);
        result.PeakLines!.Sum(l => l.Amount).Should().Be(6_000);
    }
}
