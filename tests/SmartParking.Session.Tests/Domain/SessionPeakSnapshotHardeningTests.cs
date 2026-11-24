using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Pricing;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Session.Tests.Domain;

/// <summary>
/// Low-severity hardening of the segmented peak snapshot: a hand-set fee drops the computed surcharge (SEC-SEG-04),
/// and the stored schedule is read with a window cap and never throws on damaged JSON (SEC-SEG-05).
/// </summary>
public class SessionPeakSnapshotHardeningTests
{
    private readonly Mock<IParkingSessionRepository> _sessions = new();
    private readonly Guid _lotId = Guid.NewGuid();

    /// <summary>
    /// Opens an active session with the given windows (nearly-full multiplier 1.0) and registers it in the repository mock.
    /// </summary>
    /// <param name="windows">Peak windows of the snapshot.</param>
    /// <param name="entryUtc">Entry time.</param>
    /// <returns>The session.</returns>
    private ParkingSession Open(IReadOnlyList<PeakWindowSpec> windows, DateTime entryUtc)
    {
        var snapshot = SessionPricingSnapshot.Default with { PeakWindows = windows, OccupancyMultiplier = 1.0m };
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), _lotId, Guid.NewGuid(), "A01", "51H-611.01", "sessions/x/entry.jpg", null, 95, true, snapshot,
            entryTimeUtc: entryUtc);
        _sessions.Setup(r => r.GetByIdAsync(session.Id, It.IsAny<CancellationToken>())).ReturnsAsync(session);
        return session;
    }

    /// <summary>
    /// Builds the check-out handler with the clock frozen at the exit instant and no prepaid lookup.
    /// </summary>
    /// <param name="exitUtc">Exit instant.</param>
    /// <returns>The handler.</returns>
    private ConfirmCheckOutCommandHandler Handler(DateTime exitUtc) =>
        new(_sessions.Object, new Mock<IUnitOfWork>().Object, new Mock<ISessionImageStorage>().Object,
            new Mock<IParkingLotGrpcGateway>().Object, new Mock<INotificationSender>().Object,
            NullLogger<ConfirmCheckOutCommandHandler>.Instance, new FixedTimeProvider(exitUtc));

    /// <summary>
    /// Writes the stored schedule column directly, as a damaged row would come back from the database.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="json">Raw column text.</param>
    private static void SetStoredJson(ParkingSession session, string json) =>
        typeof(ParkingSession).GetProperty(nameof(ParkingSession.PeakWindowsJson))!.SetValue(session, json);

    /// <summary>
    /// Builds a JSON array of <paramref name="count"/> valid half-hour weekday windows starting at hour 0, 1, 2…
    /// </summary>
    /// <param name="count">Number of windows (at most 24).</param>
    /// <returns>The JSON text.</returns>
    private static string ManyWindowsJson(int count) =>
        PeakWindowJson.Serialize(Enumerable.Range(0, count)
            .Select(i => Window($"{i:00}:00", $"{i:00}:30", Weekdays, 1.1m)).ToList());

    /// <summary>A manager's hand-set fee drops the computed surcharge but keeps the schedule snapshot.</summary>
    [Fact]
    public void CompleteCheckOut_FeeSetManually_DropsSurchargeAndKeepsSnapshot()
    {
        var session = Open([K1], Vn(23, 16, 45));
        var storedJson = session.PeakWindowsJson;

        session.CompleteCheckOut("51H-611.01", null, null, 95, exitTimeUtc: Vn(23, 18, 45), overriddenFeeVnd: 10_000,
            feeSetManually: true);

        session.PeakSurchargeVnd.Should().BeNull();
        session.TotalFeeVnd.Should().Be(10_000);
        session.PeakWindowsJson.Should().NotBeNull().And.Be(storedJson);
    }

    /// <summary>Manager override through the handler: no surcharge and no peak lines in the result.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ConfirmCheckOut_ManagerOverride_ShowsNoSurcharge()
    {
        var session = Open([K1], Vn(23, 16, 45));
        var command = new ConfirmCheckOutCommand(session.Id, "51H-611.01", "51H-611.01", "A01", 95, 10_000, null, null, null,
            _lotId, CallerRole: "Manager", FeeOverrideReason: "Customer complaint",
            ExitTicketCode: session.SessionCode);

        var result = await Handler(Vn(23, 18, 45)).Handle(command, CancellationToken.None);

        result.TotalFeeVnd.Should().Be(10_000);
        result.PeakSurchargeVnd.Should().BeNull();
        result.PeakLines.Should().BeEmpty();
        session.PeakSurchargeVnd.Should().BeNull();
    }

    /// <summary>A staff fee without the override right is ignored, so the computed surcharge is still recorded.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ConfirmCheckOut_StaffFeeIgnored_KeepsSurcharge()
    {
        var session = Open([K1], Vn(23, 16, 45));
        var command = new ConfirmCheckOutCommand(session.Id, "51H-611.01", "51H-611.01", "A01", 95, 10_000, null, null, null,
            _lotId, CallerRole: "Staff", FeeOverrideReason: "Customer complaint",
            ExitTicketCode: session.SessionCode);

        var result = await Handler(Vn(23, 18, 45)).Handle(command, CancellationToken.None);

        result.TotalFeeVnd.Should().Be(47_000);
        session.PeakSurchargeVnd.Should().Be(7_000);
    }

    /// <summary>More than the allowed number of windows: only the first <see cref="PeakWindowJson.MaxWindows"/> are read.</summary>
    [Fact]
    public void Deserialize_MoreThanMaxWindows_KeepsTheFirstTen()
    {
        var windows = PeakWindowJson.Deserialize(ManyWindowsJson(15));

        PeakWindowJson.MaxWindows.Should().Be(10);
        windows.Should().HaveCount(10);
        windows[9].Start.Should().Be(new TimeOnly(9, 0));
    }

    /// <summary>The session snapshot applies the same cap to a stored schedule with too many windows.</summary>
    [Fact]
    public void GetPricingSnapshot_StoredTooManyWindows_CapsAtTen()
    {
        var session = Open([K1], Vn(23, 16, 45));
        SetStoredJson(session, ManyWindowsJson(12));

        session.GetPricingSnapshot().PeakWindows.Should().HaveCount(10);
    }

    /// <summary>Damaged or hostile stored text never throws and reads as "no window" ([], not NULL).</summary>
    /// <param name="json">Stored text.</param>
    [Theory]
    [InlineData("{")]
    [InlineData("[{\"start\":")]
    [InlineData("null")]
    [InlineData("{\"start\":\"17:00\"}")]
    [InlineData("[null, 1, \"x\", {\"start\":\"25:00\",\"end\":\"19:00\",\"days\":[1],\"multiplier\":1.2}]")]
    [InlineData("[{\"start\":\"17:00\",\"end\":\"19:00\",\"days\":[1],\"multiplier\":1e400}]")]
    public void Deserialize_DamagedJson_ReturnsEmpty(string json)
    {
        var act = () => PeakWindowJson.Deserialize(json);

        act.Should().NotThrow().Which.Should().NotBeNull().And.BeEmpty();
    }

    /// <summary>Nesting deeper than the reader allows is treated as unreadable instead of throwing.</summary>
    [Fact]
    public void Deserialize_TooDeepJson_ReturnsEmpty()
    {
        var json = new string('[', 200) + new string(']', 200);

        PeakWindowJson.Deserialize(json).Should().BeEmpty();
    }

    /// <summary>Null entries are skipped and the valid ones around them are kept.</summary>
    [Fact]
    public void Deserialize_NullItems_AreSkipped()
    {
        var json = "[null," + PeakWindowJson.Serialize([K1]).Trim('[', ']') + ",null]";

        PeakWindowJson.Deserialize(json).Should().ContainSingle().Which.Start.Should().Be(new TimeOnly(17, 0));
    }

    /// <summary>A session whose stored schedule is damaged still checks out, billed with no peak window (40.000).</summary>
    [Fact]
    public void CompleteCheckOut_DamagedStoredJson_BillsWithoutWindows()
    {
        var session = Open([K1], Vn(23, 16, 45));
        SetStoredJson(session, "[{\"start\":");

        var act = () => session.CompleteCheckOut("51H-611.01", null, null, 95, exitTimeUtc: Vn(23, 18, 45));

        act.Should().NotThrow();
        session.TotalFeeVnd.Should().Be(40_000);
        session.PeakSurchargeVnd.Should().Be(0);
    }
}
