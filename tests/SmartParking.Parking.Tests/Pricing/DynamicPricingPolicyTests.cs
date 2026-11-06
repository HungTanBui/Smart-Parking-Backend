using FluentAssertions;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using Xunit;

namespace SmartParking.Parking.Tests.Pricing;

/// <summary>
/// US-6.2 / SRS 3.5.2: a car entering during a peak window (weekdays when required) gets the peak multiplier, a nearly
/// full lot (on above the threshold, off 5 points below) the occupancy multiplier; both = the higher, capped by the
/// lot's maximum; otherwise 1.0.
/// </summary>
public class DynamicPricingPolicyTests
{
    // 20 usable slots, 10 in use: 50%
    private static readonly LotSlotCounts HalfFull = new(Total: 20, Available: 10, Reserved: 2, Occupied: 8, Maintenance: 0);

    /// <summary>Vietnam wall-clock time on Wednesday 2026-11-04 (or <paramref name="day"/>) as UTC.</summary>
    private static DateTime Vn(int hour, int minute = 0, int day = 4) =>
        new DateTime(2026, 11, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);

    /// <summary>One peak window, both trigger multipliers and the cap set to <paramref name="multiplier"/>.</summary>
    private static PricingTerms Terms(string peakStart = "17:00", string peakEnd = "19:00", decimal multiplier = 1.5m) =>
        PricingTerms.Default with
        {
            PeakStart = TimeOnly.Parse(peakStart),
            PeakEnd = TimeOnly.Parse(peakEnd),
            SecondPeakStart = null,
            SecondPeakEnd = null,
            PeakWeekdaysOnly = false,
            PeakMultiplier = multiplier,
            OccupancyMultiplier = multiplier,
            MaxDynamicMultiplier = multiplier
        };

    [Fact]
    public void OffPeak_AndHalfFull_KeepsNormalPrice()
    {
        DynamicPricingPolicy.Evaluate(Terms(), Vn(10), HalfFull).Should().Be(DynamicPricingDecision.Standard);
    }

    [Theory]
    [InlineData(17, 0, true)]   // window start is included
    [InlineData(18, 59, true)]
    [InlineData(19, 0, false)]  // window end is excluded
    [InlineData(16, 59, false)]
    public void PeakWindow_IsStartInclusive_EndExclusive(int hour, int minute, bool expected)
    {
        var decision = DynamicPricingPolicy.Evaluate(Terms(), Vn(hour, minute), HalfFull);

        decision.Multiplier.Should().Be(expected ? 1.5m : 1.0m);
        decision.Reason.Should().Be(expected ? DynamicPricingReason.PeakHour : DynamicPricingReason.None);
    }

    [Theory]
    [InlineData(23, 30, true)]
    [InlineData(1, 0, true)]
    [InlineData(2, 0, false)]
    [InlineData(21, 59, false)]
    public void PeakWindow_CanCrossMidnight(int hour, int minute, bool expected)
    {
        DynamicPricingPolicy.IsInPeakWindow(new TimeOnly(22, 0), new TimeOnly(2, 0), Vn(hour, minute)).Should().Be(expected);
    }

    [Fact]
    public void EmptyPeakWindow_NeverMatches()
    {
        DynamicPricingPolicy.IsInPeakWindow(new TimeOnly(17, 0), new TimeOnly(17, 0), Vn(17)).Should().BeFalse();
    }

    [Theory]
    [InlineData(17, 20, false)] // exactly 85% is not "more than 85%"
    [InlineData(18, 20, true)]  // 90%
    [InlineData(20, 20, true)]  // full
    public void Occupancy_MustBeAbove85Percent(int inUse, int usable, bool expected)
    {
        var counts = new LotSlotCounts(usable, usable - inUse, Reserved: 0, Occupied: inUse, Maintenance: 0);

        DynamicPricingPolicy.IsHighOccupancy(counts).Should().Be(expected);
    }

    [Theory]
    [InlineData(70, 14, false)] // exactly 70%
    [InlineData(70, 15, true)]  // 75%
    [InlineData(95, 19, false)] // exactly 95%
    [InlineData(95, 20, true)]  // full
    public void Occupancy_UsesTheLotThreshold(int threshold, int inUse, bool expected)
    {
        var counts = new LotSlotCounts(20, 20 - inUse, Reserved: 0, Occupied: inUse, Maintenance: 0);

        DynamicPricingPolicy.IsHighOccupancy(counts, threshold).Should().Be(expected);
    }

    [Fact]
    public void Evaluate_ReadsTheThresholdFromTheTariff()
    {
        // 15 of 20 = 75%: nearly full for a lot set to 70%, normal for the default 85%
        var counts = new LotSlotCounts(20, 5, Reserved: 0, Occupied: 15, Maintenance: 0);

        DynamicPricingPolicy.Evaluate(Terms() with { OccupancyThresholdPercent = 70 }, Vn(10), counts)
            .Should().Be(new DynamicPricingDecision(1.5m, DynamicPricingReason.HighOccupancy));
        DynamicPricingPolicy.Evaluate(Terms(), Vn(10), counts).Should().Be(DynamicPricingDecision.Standard);
    }

    [Fact]
    public void DefaultTariff_Uses85Percent()
    {
        PricingTerms.Default.OccupancyThresholdPercent.Should().Be(DynamicPricingPolicy.DefaultOccupancyThresholdPercent).And.Be(85);
    }

    [Fact]
    public void Occupancy_JustAbove85Percent_TriggersTheMultiplier()
    {
        // 171 of 200 = 85.5%
        var counts = new LotSlotCounts(200, 29, Reserved: 21, Occupied: 150, Maintenance: 0);

        var decision = DynamicPricingPolicy.Evaluate(Terms(), Vn(10), counts);

        decision.Should().Be(new DynamicPricingDecision(1.5m, DynamicPricingReason.HighOccupancy));
    }

    [Fact]
    public void Occupancy_LeavesOutSlotsThatCannotTakeACar()
    {
        // 17 in use of 20 slots is 85%, but 2 are under maintenance and 1 unavailable: 17 of 17 usable
        var counts = new LotSlotCounts(20, 0, Reserved: 1, Occupied: 16, Maintenance: 2, Unavailable: 1);

        DynamicPricingPolicy.IsHighOccupancy(counts).Should().BeTrue();
    }

    [Fact]
    public void UsableOccupancyRate_LeavesOutBlockedSlots_OneDecimal()
    {
        DynamicPricingPolicy.UsableOccupancyRate(new LotSlotCounts(20, 0, Reserved: 1, Occupied: 16, Maintenance: 2, Unavailable: 1))
            .Should().Be(100.0);
        DynamicPricingPolicy.UsableOccupancyRate(new LotSlotCounts(3, 2, Reserved: 0, Occupied: 1, Maintenance: 0)).Should().Be(33.3);
        DynamicPricingPolicy.UsableOccupancyRate(LotSlotCounts.Empty).Should().Be(0);
    }

    [Fact]
    public void LotWithoutUsableSlots_IsNotHighOccupancy()
    {
        DynamicPricingPolicy.IsHighOccupancy(LotSlotCounts.Empty).Should().BeFalse();
        DynamicPricingPolicy.IsHighOccupancy(new LotSlotCounts(5, 0, 0, 0, Maintenance: 5)).Should().BeFalse();
    }

    [Fact]
    public void PeakAndFull_ReportBothReasons_ButApplyTheMultiplierOnce()
    {
        var full = new LotSlotCounts(10, 0, Reserved: 0, Occupied: 10, Maintenance: 0);

        DynamicPricingPolicy.Evaluate(Terms(), Vn(18), full)
            .Should().Be(new DynamicPricingDecision(1.5m, DynamicPricingReason.PeakHourAndHighOccupancy));
    }

    [Fact]
    public void Multiplier1_TurnsDynamicPricingOff()
    {
        var full = new LotSlotCounts(10, 0, Reserved: 0, Occupied: 10, Maintenance: 0);

        DynamicPricingPolicy.Evaluate(Terms(multiplier: 1.0m), Vn(18), full).Should().Be(DynamicPricingDecision.Standard);
    }

    [Fact]
    public void LotMultiplier_IsUsedAsIs()
    {
        DynamicPricingPolicy.Evaluate(Terms(multiplier: 1.2m), Vn(18), HalfFull).Multiplier.Should().Be(1.2m);
    }

    [Fact]
    public void DefaultTariff_FollowsSrs352()
    {
        var d = PricingTerms.Default;
        (d.PeakStart, d.PeakEnd, d.SecondPeakStart, d.SecondPeakEnd)
            .Should().Be((new TimeOnly(7, 0), new TimeOnly(9, 0), new TimeOnly(17, 0), new TimeOnly(19, 0)));
        (d.PeakWeekdaysOnly, d.PeakMultiplier, d.OccupancyMultiplier, d.MaxDynamicMultiplier, d.OccupancyThresholdPercent)
            .Should().Be((true, 1.2m, 1.3m, 1.5m, 85));
    }

    [Theory]
    [InlineData(7, 30, true)]
    [InlineData(9, 0, false)]
    [InlineData(12, 0, false)]
    [InlineData(17, 0, true)]
    [InlineData(18, 59, true)]
    public void DefaultTariff_HasTwoPeakWindows(int hour, int minute, bool expected)
    {
        DynamicPricingPolicy.IsPeakHour(PricingTerms.Default, Vn(hour, minute)).Should().Be(expected);
    }

    [Theory]
    [InlineData(7, true)]  // Saturday 2026-11-07
    [InlineData(8, true)]  // Sunday 2026-11-08
    [InlineData(9, false)] // Monday 2026-11-09
    public void WeekdaysOnly_SkipsTheWeekend(int day, bool weekend)
    {
        DynamicPricingPolicy.IsPeakHour(PricingTerms.Default, Vn(8, 0, day)).Should().Be(!weekend);
        DynamicPricingPolicy.IsPeakHour(PricingTerms.Default with { PeakWeekdaysOnly = false }, Vn(8, 0, day)).Should().BeTrue();
    }

    [Fact]
    public void WeekdaysOnly_UsesTheVietnamCalendarDay()
    {
        // Friday 23:30 UTC is Saturday 06:30 in Vietnam
        var terms = PricingTerms.Default with { PeakStart = new TimeOnly(6, 0), PeakEnd = new TimeOnly(7, 0) };

        DynamicPricingPolicy.IsPeakHour(terms, new DateTime(2026, 11, 6, 23, 30, 0, DateTimeKind.Utc)).Should().BeFalse();
    }

    [Fact]
    public void SecondWindow_CanBeRemoved()
    {
        var terms = PricingTerms.Default with { SecondPeakStart = null, SecondPeakEnd = null };

        DynamicPricingPolicy.IsPeakHour(terms, Vn(18)).Should().BeFalse();
        DynamicPricingPolicy.IsPeakHour(terms, Vn(8)).Should().BeTrue();
    }

    [Fact]
    public void Tc4_PeakHour_UsesThePeakMultiplier()
    {
        // 40 000 x 1.2 = 48 000 in SRS TC4
        DynamicPricingPolicy.Evaluate(PricingTerms.Default, Vn(8), nearlyFull: false)
            .Should().Be(new DynamicPricingDecision(1.2m, DynamicPricingReason.PeakHour));
    }

    [Fact]
    public void NearlyFull_UsesTheOccupancyMultiplier()
    {
        DynamicPricingPolicy.Evaluate(PricingTerms.Default, Vn(12), nearlyFull: true)
            .Should().Be(new DynamicPricingDecision(1.3m, DynamicPricingReason.HighOccupancy));
    }

    [Fact]
    public void Tc5_BothActive_UseTheHigherMultiplier()
    {
        DynamicPricingPolicy.Evaluate(PricingTerms.Default, Vn(8), nearlyFull: true)
            .Should().Be(new DynamicPricingDecision(1.3m, DynamicPricingReason.PeakHourAndHighOccupancy));
        DynamicPricingPolicy.Evaluate(PricingTerms.Default with { PeakMultiplier = 1.4m }, Vn(8), nearlyFull: true)
            .Multiplier.Should().Be(1.4m);
    }

    [Fact]
    public void Tc6_MultiplierNeverExceedsTheCap()
    {
        var terms = PricingTerms.Default with { PeakMultiplier = 1.5m, MaxDynamicMultiplier = 1.25m };

        DynamicPricingPolicy.Evaluate(terms, Vn(8), nearlyFull: false).Multiplier.Should().Be(1.25m);
    }

    [Fact]
    public void TriggerMultiplier1_TurnsOnlyThatTriggerOff()
    {
        var terms = PricingTerms.Default with { PeakMultiplier = 1.0m };

        DynamicPricingPolicy.Evaluate(terms, Vn(8), nearlyFull: false).Should().Be(DynamicPricingDecision.Standard);
        DynamicPricingPolicy.Evaluate(terms, Vn(8), nearlyFull: true)
            .Should().Be(new DynamicPricingDecision(1.3m, DynamicPricingReason.HighOccupancy));
    }

    [Theory]
    [InlineData(false, 85, false)] // exactly 85%: stays off
    [InlineData(false, 86, true)]  // above 85%: turns on
    [InlineData(true, 85, true)]   // on, still above 80%: stays on
    [InlineData(true, 81, true)]
    [InlineData(true, 80, false)]  // on, down to 80%: turns off
    [InlineData(false, 82, false)] // off, between 80 and 85: stays off
    public void NearlyFull_HasHysteresis_OnAbove85_OffAt80(bool wasActive, int inUse, bool expected)
    {
        var counts = new LotSlotCounts(100, 100 - inUse, Reserved: 0, Occupied: inUse, Maintenance: 0);

        DynamicPricingPolicy.NextOccupancySurge(wasActive, counts, 85).Should().Be(expected);
    }

    [Fact]
    public void Hysteresis_FollowsTheLotThreshold()
    {
        var counts = new LotSlotCounts(100, 34, Reserved: 0, Occupied: 66, Maintenance: 0);

        DynamicPricingPolicy.NextOccupancySurge(true, counts, 70).Should().BeTrue();   // 66% > 65%
        DynamicPricingPolicy.NextOccupancySurge(true, counts with { Occupied = 65, Available = 35 }, 70).Should().BeFalse();
    }
}
