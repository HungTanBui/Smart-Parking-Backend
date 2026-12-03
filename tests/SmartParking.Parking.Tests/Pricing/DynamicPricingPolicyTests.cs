using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Pricing;

/// <summary>
/// US-6.2 / SRS 3.5.2: a car entering during a peak window (weekdays when required) gets the peak multiplier, capped by
/// the lot's maximum; otherwise 1.0. How full the lot is never changes the price (team decision 25/11).
/// </summary>
public class DynamicPricingPolicyTests
{
    /// <summary>Vietnam wall-clock time on Wednesday 2026-11-04 (or <paramref name="day"/>) as UTC.</summary>
    private static DateTime Vn(int hour, int minute = 0, int day = 4) =>
        new DateTime(2026, 11, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);

    /// <summary>One peak window, the peak multiplier and the cap set to <paramref name="multiplier"/>.</summary>
    /// <param name="peakStart">Window start, Vietnam time "HH:mm".</param>
    /// <param name="peakEnd">Window end, Vietnam time "HH:mm".</param>
    /// <param name="multiplier">Peak multiplier and cap.</param>
    /// <returns>The tariff, with the schedule its legacy fields stand for.</returns>
    private static PricingTerms Terms(string peakStart = "17:00", string peakEnd = "19:00", decimal multiplier = 1.5m) =>
        (PricingTerms.Default with
        {
            PeakStart = TimeOnly.Parse(peakStart),
            PeakEnd = TimeOnly.Parse(peakEnd),
            SecondPeakStart = null,
            SecondPeakEnd = null,
            PeakWeekdaysOnly = false,
            PeakMultiplier = multiplier,
            MaxDynamicMultiplier = multiplier
        }).LegacyScheduled();

    /// <summary>Evaluate takes no slot counts any more: outside peak hours the price is normal however full the lot is.</summary>
    [Fact]
    public void OffPeak_KeepsNormalPrice_HoweverFullTheLot()
    {
        DynamicPricingPolicy.Evaluate(Terms(), Vn(10)).Should().Be(DynamicPricingDecision.Standard);
    }

    /// <summary>A peak window includes its start minute and excludes its end minute.</summary>
    /// <param name="hour">Vietnam hour.</param>
    /// <param name="minute">Vietnam minute.</param>
    /// <param name="expected">Whether the multiplier applies.</param>
    [Theory]
    [InlineData(17, 0, true)]   // window start is included
    [InlineData(18, 59, true)]
    [InlineData(19, 0, false)]  // window end is excluded
    [InlineData(16, 59, false)]
    public void PeakWindow_IsStartInclusive_EndExclusive(int hour, int minute, bool expected)
    {
        var decision = DynamicPricingPolicy.Evaluate(Terms(), Vn(hour, minute));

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

    [Fact]
    public void UsableOccupancyRate_LeavesOutBlockedSlots_OneDecimal()
    {
        DynamicPricingPolicy.UsableOccupancyRate(new LotSlotCounts(20, 0, Reserved: 1, Occupied: 16, Maintenance: 2, Unavailable: 1))
            .Should().Be(100.0);
        DynamicPricingPolicy.UsableOccupancyRate(new LotSlotCounts(3, 2, Reserved: 0, Occupied: 1, Maintenance: 0)).Should().Be(33.3);
        DynamicPricingPolicy.UsableOccupancyRate(LotSlotCounts.Empty).Should().Be(0);
    }

    /// <summary>A peak multiplier of 1.0 means no dynamic price.</summary>
    [Fact]
    public void Multiplier1_TurnsDynamicPricingOff()
    {
        DynamicPricingPolicy.Evaluate(Terms(multiplier: 1.0m), Vn(18)).Should().Be(DynamicPricingDecision.Standard);
    }

    /// <summary>The lot's peak multiplier is used as it is.</summary>
    [Fact]
    public void LotMultiplier_IsUsedAsIs()
    {
        DynamicPricingPolicy.Evaluate(Terms(multiplier: 1.2m), Vn(18)).Multiplier.Should().Be(1.2m);
    }

    /// <summary>The default tariff has the SRS 3.5.2 peak windows, multiplier and cap.</summary>
    [Fact]
    public void DefaultTariff_FollowsSrs352()
    {
        var d = PricingTerms.Default;
        (d.PeakStart, d.PeakEnd, d.SecondPeakStart, d.SecondPeakEnd)
            .Should().Be((new TimeOnly(7, 0), new TimeOnly(9, 0), new TimeOnly(17, 0), new TimeOnly(19, 0)));
        (d.PeakWeekdaysOnly, d.PeakMultiplier, d.MaxDynamicMultiplier)
            .Should().Be((true, 1.2m, 1.5m));
    }

    /// <summary>Verifies the default tariff exposes its two SRS 3.5.2 peak windows.</summary>
    /// <param name="hour">Vietnam hour.</param>
    /// <param name="minute">Vietnam minute.</param>
    /// <param name="expected">Whether peak pricing applies.</param>
    [Theory]
    [InlineData(7, 30, true)]
    [InlineData(9, 0, false)]
    [InlineData(12, 0, false)]
    [InlineData(17, 0, true)]
    [InlineData(18, 59, true)]
    public void DefaultTariff_HasTwoPeakWindows(int hour, int minute, bool expected)
    {
        DynamicPricingPolicy.PeakMultiplierAt(PricingTerms.Default, Vn(hour, minute)).HasValue.Should().Be(expected);
        DynamicPricingPolicy.Evaluate(PricingTerms.Default, Vn(hour, minute)).Reason
            .Should().Be(expected ? DynamicPricingReason.PeakHour : DynamicPricingReason.None);
    }

    /// <summary>Verifies weekday-only peak tariffs skip Saturday and Sunday.</summary>
    /// <param name="day">Day of November 2026.</param>
    /// <param name="weekend">Whether the day is a weekend.</param>
    [Theory]
    [InlineData(7, true)]  // Saturday 2026-11-07
    [InlineData(8, true)]  // Sunday 2026-11-08
    [InlineData(9, false)] // Monday 2026-11-09
    public void WeekdaysOnly_SkipsTheWeekend(int day, bool weekend)
    {
        DynamicPricingPolicy.PeakMultiplierAt(PricingTerms.Default, Vn(8, 0, day)).HasValue.Should().Be(!weekend);
        DynamicPricingPolicy.PeakMultiplierAt((PricingTerms.Default with { PeakWeekdaysOnly = false }).LegacyScheduled(), Vn(8, 0, day)).Should().Be(1.2m);
    }

    /// <summary>Verifies weekday checks evaluate in Vietnam time rather than UTC date.</summary>
    [Fact]
    public void WeekdaysOnly_UsesTheVietnamCalendarDay()
    {
        // Friday 23:30 UTC is Saturday 06:30 in Vietnam
        var terms = (PricingTerms.Default with { PeakStart = new TimeOnly(6, 0), PeakEnd = new TimeOnly(7, 0) }).LegacyScheduled();

        DynamicPricingPolicy.PeakMultiplierAt(terms, new DateTime(2026, 11, 6, 23, 30, 0, DateTimeKind.Utc)).Should().BeNull();
        DynamicPricingPolicy.Evaluate(terms, new DateTime(2026, 11, 6, 23, 30, 0, DateTimeKind.Utc))
            .Should().Be(DynamicPricingDecision.Standard);
    }

    /// <summary>Verifies removing the second peak window leaves only the first window active.</summary>
    [Fact]
    public void SecondWindow_CanBeRemoved()
    {
        var terms = (PricingTerms.Default with { SecondPeakStart = null, SecondPeakEnd = null }).LegacyScheduled();

        DynamicPricingPolicy.PeakMultiplierAt(terms, Vn(18)).Should().BeNull();
        DynamicPricingPolicy.PeakMultiplierAt(terms, Vn(8)).Should().Be(1.2m);
    }

    /// <summary>SRS TC4: entering in a peak hour applies the peak multiplier.</summary>
    [Fact]
    public void Tc4_PeakHour_UsesThePeakMultiplier()
    {
        // 40 000 x 1.2 = 48 000 in SRS TC4
        DynamicPricingPolicy.Evaluate(PricingTerms.Default, Vn(8))
            .Should().Be(new DynamicPricingDecision(1.2m, DynamicPricingReason.PeakHour));
    }

    /// <summary>SRS TC6: the multiplier never exceeds the lot's cap.</summary>
    [Fact]
    public void Tc6_MultiplierNeverExceedsTheCap()
    {
        var terms = PricingTerms.Default with { PeakMultiplier = 1.5m, MaxDynamicMultiplier = 1.25m };

        DynamicPricingPolicy.Evaluate(terms, Vn(8)).Multiplier.Should().Be(1.25m);
    }

}
