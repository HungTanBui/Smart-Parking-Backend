using System.Diagnostics;
using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Application.Features.Sessions.Commands.RecognizeVehicle;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.Booking;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Session.Tests.Application.Commands;

/// <summary>
/// Review H2 (decision 20/11): a booking made before time-segmented peak pricing keeps the old rule for its stay; a
/// new booking bills the stay by segment. Also SEC-SEG-01: a session left for years still checks out quickly.
/// </summary>
public class OldBookingRuleTests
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
    /// Opens a booked-slot session at Mon 17:00 with K1 captured (occupancy 1.0), prepaid by a booking for 17:00-19:00.
    /// </summary>
    /// <param name="paid">Amount paid for the booking.</param>
    /// <param name="segmented">Whether Booking priced it by segment.</param>
    /// <returns>The session.</returns>
    private ParkingSession OpenBooked(long paid, bool segmented)
    {
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), _lotId, Guid.NewGuid(), "A01", "51H-611.01", "sessions/x/entry.jpg", null, 95, true,
            SessionPricingSnapshot.Default with { PeakWindows = [K1], OccupancyMultiplier = 1.0m },
            entryTimeUtc: Vn(23, 17, 0), reservationId: Guid.NewGuid());
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _sessions.Setup(r => r.GetActiveByNormalizedPlateAsync("51H61101", _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _prepaid.Setup(p => p.FindAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(
                session.ReservationId!.Value, "RSV-1", paid, StartTimeUtc: Vn(23, 17, 0), EndTimeUtc: Vn(23, 19, 0),
                SegmentedPricing: segmented));
        return session;
    }

    /// <summary>
    /// Builds a staff check-out command.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <returns>The command.</returns>
    private ConfirmCheckOutCommand CheckOut(ParkingSession session) =>
        new(session.Id, "51H-611.01", "51H-611.01", "A01", 95, null, null, null, null, _lotId, CallerRole: "Staff");

    /// <summary>Old booking paid 40.000 for 17-19, leaves 19:45: old rule 50.000 − 40.000 = 10.000 (not 18.000).</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OldBooking_Overstay_OwesOldRuleDifference()
    {
        var session = OpenBooked(40_000, segmented: false);

        var result = await Handler(Vn(23, 19, 45)).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(10_000);
        session.PeakWindowsJson.Should().BeNull();
        session.PeakSurchargeVnd.Should().Be(0);
    }

    /// <summary>New booking paid 48.000 for 17-19, leaves 19:45: segmented 58.000 − 48.000 = 10.000.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task NewBooking_Overstay_OwesSegmentedDifference()
    {
        var session = OpenBooked(48_000, segmented: true);

        var result = await Handler(Vn(23, 19, 45)).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(10_000);
        session.PeakWindowsJson.Should().NotBeNull();
    }

    /// <summary>An old booking leaving inside its window owes nothing.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task OldBooking_InsideWindow_OwesNothing()
    {
        var session = OpenBooked(40_000, segmented: false);

        var result = await Handler(Vn(23, 18, 50)).Handle(CheckOut(session), CancellationToken.None);

        result.TotalFeeVnd.Should().Be(0);
    }

    /// <summary>The gate exit estimate applies the same old rule to an old booking (real clock: both windows all day).</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task GateExit_OldBooking_EstimatesWithTheOldRule()
    {
        var everyDay = new[] { 1, 2, 3, 4, 5, 6, 7 };
        var allDay = new[] { Window("00:00", "23:59", everyDay, 1.2m), Window("23:59", "00:00", everyDay, 1.2m) };
        var entry = DateTime.UtcNow.AddMinutes(-30);
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), _lotId, Guid.NewGuid(), "G-B02", "51K-882.99", "", null, 95, true,
            SessionPricingSnapshot.Default with { PeakWindows = allDay, OccupancyMultiplier = 1.0m, OvernightFeeVnd = 0 },
            entryTimeUtc: entry, reservationId: Guid.NewGuid());
        _sessions.Setup(r => r.GetActiveByNormalizedPlateAsync("51K88299", _lotId, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        // The booking window ended before the stay, so the prepaid amount is a credit
        _prepaid.Setup(p => p.FindAsync(session.EntryLicensePlate, _lotId, session.EntryTimeUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PrepaidBookingInfo(
                session.ReservationId!.Value, "RSV-2", 10_000, StartTimeUtc: entry.AddHours(-3), EndTimeUtc: entry.AddHours(-2)));
        var vision = new Mock<IVisionPlateRecognizer>();
        vision.Setup(v => v.RecognizePlateAsync(It.IsAny<byte[]>(), "image/jpeg", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new VisionPlateRecognitionResult(true, "51K-882.99", true, 97, "Car", null, null, null, "OK"));
        var handler = new RecognizeVehicleCommandHandler(
            vision.Object, _sessions.Object, new Mock<IParkingLotGrpcGateway>().Object, new Mock<ISessionImageStorage>().Object, _prepaid.Object);

        var result = await handler.Handle(new RecognizeVehicleCommand([0xFF, 0xD8, 0xFF], "image/jpeg", "checkout", _lotId), CancellationToken.None);

        // Old rule: 30.000 (no surcharge) − 10.000 paid; the segmented rule would give 36.000 − 10.000
        result.EstimatedFee.Should().Be(20_000);
        result.PeakSurchargeVnd.Should().Be(0);
    }

    /// <summary>An older Booking that does not send segmented_pricing is read as an old booking.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Lookup_OlderBookingWithoutTheField_IsOldRule()
    {
        var client = new Mock<BookingGrpc.BookingGrpcClient>();
        client.Setup(x => x.CheckActiveBookingForCheckInAsync(It.IsAny<CheckActiveBookingRequest>(),
                It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<CheckActiveBookingResponse>(
                Task.FromResult(new CheckActiveBookingResponse { HasActiveBooking = true, ReservationId = Guid.NewGuid().ToString(), TotalAmount = 40_000 }),
                Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { }));
        var lookup = new PrepaidBookingGrpcLookup(client.Object, NullLogger<PrepaidBookingGrpcLookup>.Instance);

        var info = await lookup.FindAsync("51H-611.01", _lotId, Vn(23, 17, 0));

        info!.SegmentedPricing.Should().BeFalse();
        var snapshot = SessionPricingSnapshot.Default with { PeakWindows = [K1], OccupancyMultiplier = 1.0m };
        PrepaidBookingInfo.PricingFor(info, snapshot).PeakWindows.Should().BeNull();
        PrepaidBookingInfo.PricingFor(info with { SegmentedPricing = true }, snapshot).PeakWindows.Should().NotBeNull();
        PrepaidBookingInfo.PricingFor(null, snapshot).PeakWindows.Should().NotBeNull();
    }

    /// <summary>
    /// A session left for two years checks out in under 200 ms (peak windows evaluated up to the cap); best of three
    /// sessions timed so a busy test machine does not make the check flaky.
    /// </summary>
    [Fact]
    public void TwoYearSession_ChecksOutFast()
    {
        var best = long.MaxValue;
        var allocated = long.MaxValue;
        for (var run = 0; run < 3; run++)
        {
            var session = ParkingSession.CreateCheckIn(
                Guid.NewGuid(), _lotId, Guid.NewGuid(), "A01", "51H-611.01", "sessions/x/entry.jpg", null, 95, true,
                SessionPricingSnapshot.Default with { PeakWindows = [K1, K2], OccupancyMultiplier = 1.3m },
                entryTimeUtc: Vn(23, 8, 0));
            var before = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();

            session.CompleteCheckOut("51H-611.01", null, null, 95, exitTimeUtc: Vn(23, 8, 0).AddDays(730));

            watch.Stop();
            best = Math.Min(best, watch.ElapsedMilliseconds);
            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
            session.TotalFeeVnd.Should().BeGreaterThan(0);
            session.PeakSurchargeVnd.Should().BeGreaterThan(0);
        }

        best.Should().BeLessThan(200);
        allocated.Should().BeLessThan(64L * 1024 * 1024);
    }
}
