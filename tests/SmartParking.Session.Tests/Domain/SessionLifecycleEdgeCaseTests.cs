using FluentAssertions;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Pricing;

namespace SmartParking.Session.Tests.Domain;

public class SessionLifecycleEdgeCaseTests
{
    private static readonly DateTime Entry = new(2026, 11, 2, 1, 0, 0, DateTimeKind.Utc);

    /// <summary>Creates an active session with an explicitly captured empty peak schedule.</summary>
    /// <returns>The session.</returns>
    private static ParkingSession Create() => ParkingSession.CreateCheckIn(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "a1", "51A12345", "entry.jpg", null, 95, true, SessionPricingSnapshot.Default with { PeakWindows = [] }, entryTimeUtc: Entry);

    /// <summary>Checks invalid exit plates and repeated checkout preserve the completed session.</summary>
    [Fact]
    public void CompleteCheckOut_InvalidOrRepeatedExit_ThrowsWithoutOverwritingExit()
    {
        var session = Create();
        session.Invoking(s => s.CompleteCheckOut(" ", null, null, 10)).Should().Throw<ArgumentException>().Which.ParamName.Should().Be("exitLicensePlate");
        session.Status.Should().Be(ParkingSessionStatus.Active);
        var exit = Entry.AddHours(2);
        session.CompleteCheckOut("51A12345", "exit.jpg", null, 105, exitTimeUtc: exit);
        session.Status.Should().Be(ParkingSessionStatus.Completed); session.ExitConfidence.Should().Be(100); session.ExitTimeUtc.Should().Be(exit);
        session.Invoking(s => s.CompleteCheckOut("51A12345", null, null, 90, exitTimeUtc: exit.AddHours(1))).Should().Throw<InvalidOperationException>();
        session.Invoking(s => s.UseWholeStayPricing()).Should().Throw<InvalidOperationException>();
        session.ExitTimeUtc.Should().Be(exit);
    }

    /// <summary>Checks offline fee reconciliation clears default notes, clamps negative fees and runs once.</summary>
    [Fact]
    public void ApplyReconciledFee_OfflineCheckout_ClearsPendingAndPreservesOriginalExit()
    {
        var session = Create(); var exit = Entry.AddHours(2); var reservation = Guid.NewGuid();
        session.CompleteCheckOut("51A12345", null, null, 95, exitTimeUtc: exit, feePendingReconciliation: true);
        session.TotalFeeVnd.Should().Be(0); session.FeePendingReconciliation.Should().BeTrue(); session.PeakSurchargeVnd.Should().BeNull();
        session.ApplyReconciledFee(-1, reservation, null, exit.AddMinutes(10)).Should().BeTrue();
        session.TotalFeeVnd.Should().Be(0); session.ReservationId.Should().Be(reservation); session.Notes.Should().BeNull();
        session.FeePendingReconciliation.Should().BeFalse(); session.FeeReconciledAtUtc.Should().Be(exit.AddMinutes(10)); session.ExitTimeUtc.Should().Be(exit);
        session.ApplyReconciledFee(100, Guid.NewGuid(), "changed", exit.AddHours(1)).Should().BeFalse();
        session.TotalFeeVnd.Should().Be(0); session.ReservationId.Should().Be(reservation); session.Notes.Should().BeNull();
    }

    /// <summary>Checks explicit reconciliation notes are trimmed and a previously linked booking is preserved.</summary>
    [Fact]
    public void ApplyReconciledFee_ExistingReservation_PreservesBookingAndStoresNote()
    {
        var session = Create(); var reservation = Guid.NewGuid();
        session.LinkReservation(Guid.Empty); session.ReservationId.Should().BeNull();
        session.LinkReservation(reservation); session.LinkReservation(Guid.NewGuid());
        session.CompleteCheckOut("51A12345", null, null, 80, exitTimeUtc: Entry.AddHours(1), notes: " operator note ", feePendingReconciliation: true);
        session.ApplyReconciledFee(30000, Guid.NewGuid(), " reconciled ", Entry.AddHours(2)).Should().BeTrue();
        session.TotalFeeVnd.Should().Be(30000); session.Notes.Should().Be("reconciled"); session.ReservationId.Should().Be(reservation);
        session.MarkSlotReleased(); session.MarkBookingCompleted();
        session.SlotReleased.Should().BeTrue(); session.BookingCompleted.Should().BeTrue();
    }

    /// <summary>Checks manual fee overrides suppress computed surcharges and negative overrides use the computed tariff.</summary>
    /// <param name="overrideFee">The operator override.</param>
    /// <param name="expectedFee">The charged fee.</param>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(12000, 12000)]
    [InlineData(-1, 30000)]
    public void CompleteCheckOut_ManualOverride_ChargesValidOverrideOrCalculatedFee(long overrideFee, long expectedFee)
    {
        var session = Create();
        session.CompleteCheckOut("51A12345", null, null, -1, exitTimeUtc: Entry.AddMinutes(60), overriddenFeeVnd: overrideFee, feeSetManually: true);
        session.TotalFeeVnd.Should().Be(expectedFee); session.PeakSurchargeVnd.Should().BeNull(); session.ExitConfidence.Should().Be(0);
    }

    /// <summary>Checks empty schedules bypass whole-stay occupancy multipliers and nonpositive stays remain free.</summary>
    /// <param name="minutes">The stay duration.</param>
    /// <param name="expected">The expected fee.</param>
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(15, 0)]
    [InlineData(16, 30000)]
    public void CalculateSegmented_EmptySchedule_UsesBaseTariff(int minutes, long expected)
    {
        var result = SessionFeeCalculator.CalculateDetailed(Entry, Entry.AddMinutes(minutes), SessionPricingSnapshot.Default with { PeakWindows = [], DynamicMultiplier = 3m });
        result.FeeVnd.Should().Be(expected);
        result.TotalMinutes.Should().Be(Math.Max(1, minutes));
    }

    /// <summary>Checks malformed wire windows are rejected before pricing.</summary>
    /// <param name="start">The start time.</param>
    /// <param name="end">The end time.</param>
    /// <param name="multiplier">The multiplier.</param>
    [Theory]
    [InlineData(null, "09:00", 2)]
    [InlineData("25:00", "09:00", 2)]
    [InlineData("08:00", "bad", 2)]
    [InlineData("08:00", "09:00", double.NaN)]
    [InlineData("08:00", "09:00", double.PositiveInfinity)]
    [InlineData("08:00", "09:00", 1000001)]
    public void PeakWindowTryParse_InvalidWireInput_ReturnsNoWindow(string? start, string end, double multiplier)
    {
        PeakWindowSpec.TryParse(start, end, [1], multiplier, out var result).Should().BeFalse(); result.Should().BeNull();
    }

    /// <summary>Checks midnight windows collapse duplicate days, ignore invalid days and preserve ISO Sunday.</summary>
    [Fact]
    public void PeakWindowTryParse_CrossMidnight_NormalizesDays()
    {
        PeakWindowSpec.TryParse("22:00", "06:00", [7, 1, 1, 0, 8], 1.5, out var window).Should().BeTrue();
        window!.CrossesMidnight.Should().BeTrue(); window.IsEmpty.Should().BeFalse(); window.IsoDays.Should().Equal(1, 7);
        window.Days.Should().BeEquivalentTo([DayOfWeek.Monday, DayOfWeek.Sunday]);
        PeakWindowSpec.TryParse("08:00", "09:00", [0, 8], 2, out _).Should().BeFalse();
        var reasons = new List<string>();
        PeakWindowSpec.ParseAll([(Start: "bad", End: "09:00", IsoDays: (IEnumerable<int>)[1], Multiplier: 2d)], reasons.Add).Should().BeEmpty();
        reasons.Should().ContainSingle().Which.Should().Be("unreadable window");
    }
}
