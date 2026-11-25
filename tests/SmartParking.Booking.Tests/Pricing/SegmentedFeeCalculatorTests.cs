using System.Diagnostics;
using System.Globalization;
using FluentAssertions;
using SmartParking.Shared.Pricing;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Booking.Tests.Pricing;

/// <summary>
/// Table-driven tests of <see cref="SegmentedFeeCalculator"/> (contract v2, section 1.9) plus the monotonicity
/// properties P1/P2 and the invariants of section 1.6. Compiled into both the Booking and the Session test projects.
/// </summary>
public class SegmentedFeeCalculatorTests
{
    /// <summary>
    /// Runs the calculator for a table row.
    /// </summary>
    /// <param name="c">The row.</param>
    /// <param name="grace">Whether grace is enabled.</param>
    /// <returns>The breakdown.</returns>
    private static FeeBreakdown Run(SegmentedCase c, bool grace) =>
        SegmentedFeeCalculator.Calculate(
            c.EntryUtc, c.ExitUtc, c.Tariff with { GraceEnabled = grace }, c.Windows, c.OccupancyMultiplier, c.MaxMultiplier);

    /// <summary>
    /// Runs the calculator with the default tariff.
    /// </summary>
    /// <param name="entry">Entry UTC.</param>
    /// <param name="exit">Exit UTC.</param>
    /// <param name="windows">Windows.</param>
    /// <param name="grace">Grace flag.</param>
    /// <param name="occupancy">Nearly-full multiplier.</param>
    /// <param name="cap">Lot cap.</param>
    /// <returns>The breakdown.</returns>
    private static FeeBreakdown Run(
        DateTime entry, DateTime exit, IReadOnlyList<PeakWindowSpec>? windows, bool grace = false, decimal occupancy = 1.0m, decimal cap = 1.5m) =>
        SegmentedFeeCalculator.Calculate(entry, exit, TariffSpec.Default with { GraceEnabled = grace }, windows, occupancy, cap);

    /// <summary>
    /// Rounds up to a multiple of 1.000.
    /// </summary>
    /// <param name="value">Amount.</param>
    /// <returns>The rounded amount.</returns>
    private static long Ceil1000(decimal value) => (long)(Math.Ceiling(value / 1000m) * 1000m);

    /// <summary>Every number of every row of the contract table.</summary>
    /// <param name="id">Row id.</param>
    /// <param name="grace">Grace on (Session) or off (Booking).</param>
    [Theory]
    [MemberData(nameof(SegmentedPricingCases.RowIds), MemberType = typeof(SegmentedPricingCases))]
    public void Calculate_MatchesContractTable(string id, bool grace)
    {
        var c = Get(id);

        var fee = Run(c, grace);

        fee.RawMinutes.Should().Be(c.ExpectedRaw);
        fee.BilledMinutes.Should().Be(c.ExpectedBilled);
        fee.GraceApplied.Should().Be(c.ExpectedGrace);
        fee.BaseTimeFee.Should().Be(c.ExpectedBase);
        fee.PeakSurchargeBeforeRounding.Should().Be(c.ExpectedSurchargeRaw);
        fee.PeakSurcharge.Should().Be(c.ExpectedSurcharge);
        fee.SurchargeBasisMinutes.Should().Be(c.ExpectedBasis);
        fee.OvernightPeriods.Should().Be(c.ExpectedOvernightPeriods);
        fee.OvernightFee.Should().Be(c.ExpectedOvernightFee);
        fee.Total.Should().Be(c.ExpectedTotal);
        fee.TimeFee.Should().Be(c.ExpectedBase + c.ExpectedSurcharge);
        fee.PeakMinutes.Should().Be(c.ExpectedLines.Where(l => l.Kind == PeakLineKind.Peak).Sum(l => l.Minutes));

        var actualLines = fee.PeakLines.Select(l => new ExpectedLine(
            l.Kind, l.WindowStartUtc, l.WindowEndUtc,
            l.ScheduleStart?.ToString("HH:mm", CultureInfo.InvariantCulture),
            l.ScheduleEnd?.ToString("HH:mm", CultureInfo.InvariantCulture),
            l.Minutes, l.Multiplier, l.Amount)).ToList();
        actualLines.Should().BeEquivalentTo(c.ExpectedLines, o => o.WithStrictOrdering());

        if (c.ExpectedSurchargeBlocks is not null)
        {
            fee.SurchargeBlocks.Select(b => b.Surcharge).Should().Equal(c.ExpectedSurchargeBlocks);
        }
    }

    /// <summary>Sums, rounding and UTC kinds hold for every row.</summary>
    /// <param name="id">Row id.</param>
    /// <param name="grace">Grace on or off.</param>
    [Theory]
    [MemberData(nameof(SegmentedPricingCases.RowIds), MemberType = typeof(SegmentedPricingCases))]
    public void Calculate_InternalSumsAreConsistent(string id, bool grace)
    {
        var fee = Run(Get(id), grace);

        fee.PeakLines.Sum(l => l.Amount).Should().Be(fee.PeakSurcharge);
        fee.Blocks.Sum(b => b.Price).Should().Be(fee.BaseTimeFee);
        fee.SurchargeBlocks.Sum(b => b.Surcharge).Should().Be(fee.PeakSurchargeBeforeRounding);
        // Blocks are empty inside the grace period (contract 1.2), so assert "no block with a surcharge"
        fee.Blocks.Where(b => b.Surcharge != 0).Should().BeEmpty();
        fee.Total.Should().Be(fee.BaseTimeFee + fee.PeakSurcharge + fee.OvernightFee);
        (fee.PeakSurcharge % 1000).Should().Be(0);
        fee.PeakSurcharge.Should().BeGreaterThanOrEqualTo(fee.PeakSurchargeBeforeRounding);
        fee.PeakSurcharge.Should().BeLessThan(fee.PeakSurchargeBeforeRounding + 1000);
        fee.Blocks.Select(b => b.StartUtc.Kind).Concat(fee.Blocks.Select(b => b.EndUtc.Kind))
            .Concat(fee.PeakLines.Select(l => l.WindowStartUtc.Kind)).Concat(fee.PeakLines.Select(l => l.WindowEndUtc.Kind))
            .Should().NotContain(k => k != DateTimeKind.Utc);
    }

    /// <summary>The full-stay blocks of a 26h stay: first block, 23 hourly blocks cut at 24h, one extended block.</summary>
    [Fact]
    public void Blocks_ForTwentySixHours_AreCutAtTwentyFourHours()
    {
        var c = Get("6");

        var fee = Run(c, grace: false);

        fee.Blocks.Should().HaveCount(25);
        fee.Blocks[0].Kind.Should().Be(FeeBlockKind.FirstBlock);
        fee.Blocks[0].Minutes.Should().Be(90);
        fee.Blocks[0].Price.Should().Be(30_000);
        fee.Blocks[23].Kind.Should().Be(FeeBlockKind.Hourly);
        fee.Blocks[23].Minutes.Should().Be(30);
        fee.Blocks[24].Kind.Should().Be(FeeBlockKind.Extended);
        fee.Blocks[24].Minutes.Should().Be(120);
        fee.Blocks[24].Price.Should().Be(75_000);
        fee.Blocks[24].EndUtc.Should().Be(c.EntryUtc.AddMinutes(1560));
    }

    /// <summary>Blocks of a two-hour stay match the JSON sample of the contract.</summary>
    [Fact]
    public void Blocks_ForTwoHours_AreFirstBlockAndOneShortHour()
    {
        var c = Get("1");

        var fee = Run(c, grace: false);

        fee.Blocks.Select(b => (b.Kind, b.Minutes, b.Price)).Should().Equal(
            (FeeBlockKind.FirstBlock, 90, 30_000L), (FeeBlockKind.Hourly, 30, 10_000L));
        fee.Blocks[0].StartUtc.Should().Be(c.EntryUtc);
        fee.Blocks[1].EndUtc.Should().Be(c.EntryUtc.AddMinutes(120));
    }

    /// <summary>A block may end after the real exit because of the rounding to 15 minutes.</summary>
    [Fact]
    public void Blocks_EndAfterRealExit_WhenRounded()
    {
        var entry = Vn(23, 10, 0);

        var fee = Run(entry, entry.AddMinutes(100), null);

        fee.RawMinutes.Should().Be(100);
        fee.BilledMinutes.Should().Be(105);
        fee.Blocks[^1].EndUtc.Should().Be(entry.AddMinutes(105));
    }

    /// <summary>The surcharge blocks stop at the winning mark, not at the end of the stay.</summary>
    [Fact]
    public void SurchargeBlocks_StopAtTheWinningMark()
    {
        var fee = Run(Get("3"), grace: false);

        fee.SurchargeBlocks.Sum(b => b.Minutes).Should().Be(135);
    }

    /// <summary>P1: the surcharge and the total never fall when the exit is one minute later (to 50 hours).</summary>
    /// <param name="grace">Grace on or off.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Monotonic_OneMinuteSweep(bool grace)
    {
        AssertNeverDecreases(Vn(23, 17, 0), [K1], 1, 3000, grace);
    }

    /// <summary>P2: same for a long stay swept every 15 minutes to 48 hours, with two windows.</summary>
    /// <param name="grace">Grace on or off.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Monotonic_FifteenMinuteSweep_LongStay(bool grace)
    {
        AssertNeverDecreases(Vn(23, 8, 0), [K1, K2], 15, 2880, grace);
    }

    /// <summary>
    /// Sweeps the exit and fails when the surcharge or the total goes down.
    /// </summary>
    /// <param name="entry">Entry UTC.</param>
    /// <param name="windows">Windows.</param>
    /// <param name="step">Step in minutes.</param>
    /// <param name="max">Last stay length in minutes.</param>
    /// <param name="grace">Grace flag.</param>
    private static void AssertNeverDecreases(DateTime entry, IReadOnlyList<PeakWindowSpec> windows, int step, int max, bool grace)
    {
        var violations = new List<string>();
        long previousSurcharge = -1, previousTotal = -1;
        for (var m = step; m <= max; m += step)
        {
            var fee = Run(entry, entry.AddMinutes(m), windows, grace);
            if (fee.PeakSurcharge < previousSurcharge || fee.Total < previousTotal)
            {
                violations.Add($"{m} min: surcharge {fee.PeakSurcharge} (was {previousSurcharge}), total {fee.Total} (was {previousTotal})");
            }

            previousSurcharge = fee.PeakSurcharge;
            previousTotal = fee.Total;
        }

        violations.Should().BeEmpty();
    }

    /// <summary>P1 chosen points: leaving at 19:00 / 19:15 / 19:30 / 19:45.</summary>
    /// <param name="exitHour">Exit hour (Vietnam).</param>
    /// <param name="exitMinute">Exit minute.</param>
    /// <param name="expectedTotal">Expected total.</param>
    [Theory]
    [InlineData(19, 0, 48_000)]
    [InlineData(19, 15, 48_000)]
    [InlineData(19, 30, 48_000)]
    [InlineData(19, 45, 58_000)]
    public void Monotonic_ChosenPoints_AroundTheEndOfTheWindow(int exitHour, int exitMinute, long expectedTotal)
    {
        var fee = Run(Vn(23, 17, 0), Vn(23, exitHour, exitMinute), [K1]);

        fee.Total.Should().Be(expectedTotal);
        fee.PeakSurcharge.Should().Be(8_000);
    }

    /// <summary>P2 chosen points: 24h, 24h15, 26h and 30h.</summary>
    [Fact]
    public void Monotonic_LongStayChosenPoints()
    {
        var entry = Vn(23, 8, 0);

        long At(DateTime exit) => Run(entry, exit, [K1, K2]).Total;

        At(Vn(24, 8, 0)).Should().Be(321_000);
        At(Vn(24, 8, 15)).Should().Be(411_000);
        At(Vn(24, 10, 0)).Should().Be(411_000);
        At(Vn(24, 14, 0)).Should().Be(411_000);
    }

    /// <summary>A stay wholly inside one window pays ceil1000(base x (m - 1)).</summary>
    /// <param name="minutes">Stay length from 17:00.</param>
    /// <param name="baseFee">Base fee for that length.</param>
    /// <param name="multiplier">Window multiplier.</param>
    [Theory]
    [InlineData(15, 30_000, 1.2)]
    [InlineData(60, 30_000, 1.2)]
    [InlineData(90, 30_000, 1.2)]
    [InlineData(105, 40_000, 1.2)]
    [InlineData(120, 40_000, 1.2)]
    [InlineData(60, 30_000, 1.5)]
    [InlineData(105, 40_000, 1.5)]
    [InlineData(120, 40_000, 1.5)]
    public void WholeStayInsideOneWindow_SurchargeIsBaseTimesFactor(int minutes, long baseFee, double multiplier)
    {
        var m = (decimal)multiplier;
        var window = Window("17:00", "19:00", Weekdays, m);

        var fee = Run(Vn(23, 17, 0), Vn(23, 17, 0).AddMinutes(minutes), [window]);

        fee.BaseTimeFee.Should().Be(baseFee);
        fee.PeakSurcharge.Should().Be(Ceil1000(baseFee * (m - 1)));
    }

    /// <summary>A nearly-full multiplier for the whole stay with no window follows the same formula.</summary>
    /// <param name="minutes">Stay length.</param>
    /// <param name="baseFee">Base fee.</param>
    /// <param name="multiplier">Nearly-full multiplier.</param>
    [Theory]
    [InlineData(60, 30_000, 1.3)]
    [InlineData(120, 40_000, 1.3)]
    [InlineData(1440, 260_000, 1.1)]
    [InlineData(1560, 335_000, 1.1)]
    [InlineData(1800, 335_000, 1.3)]
    [InlineData(3000, 485_000, 1.3)]
    [InlineData(3000, 485_000, 1.5)]
    public void NearlyFullForTheWholeStay_SurchargeIsBaseTimesFactor(int minutes, long baseFee, double multiplier)
    {
        var m = (decimal)multiplier;
        var entry = Vn(23, 10, 0);

        var fee = Run(entry, entry.AddMinutes(minutes), null, occupancy: m);

        fee.BaseTimeFee.Should().Be(baseFee);
        fee.PeakSurcharge.Should().Be(Ceil1000(baseFee * (m - 1)));
        fee.PeakLines.Should().OnlyContain(l => l.Kind == PeakLineKind.Occupancy);
        fee.PeakMinutes.Should().Be(0);
    }

    /// <summary>Windows that cannot apply are ignored: empty, no days, multiplier at or below 1.</summary>
    /// <param name="start">Start.</param>
    /// <param name="end">End.</param>
    /// <param name="dayCount">Number of weekdays (0 = none).</param>
    /// <param name="multiplier">Multiplier.</param>
    [Theory]
    [InlineData("17:00", "17:00", 5, 1.2)]
    [InlineData("17:00", "19:00", 0, 1.2)]
    [InlineData("17:00", "19:00", 5, 1.0)]
    [InlineData("17:00", "19:00", 5, 0.8)]
    public void UnusableWindows_AreIgnored(string start, string end, int dayCount, double multiplier)
    {
        var window = Window(start, end, Weekdays.Take(dayCount), (decimal)multiplier);

        var fee = Run(Vn(23, 17, 0), Vn(23, 19, 0), [window]);

        fee.PeakSurcharge.Should().Be(0);
        fee.PeakLines.Should().BeEmpty();
        fee.SurchargeBasisMinutes.Should().Be(0);
        fee.Total.Should().Be(40_000);
    }

    /// <summary>A window multiplier is rounded to two decimals before use (1.234 becomes 1.23).</summary>
    [Fact]
    public void WindowMultiplier_IsRoundedToTwoDecimals()
    {
        var fee = Run(Vn(23, 17, 0), Vn(23, 19, 0), [Window("17:00", "19:00", Weekdays, 1.234m)]);

        fee.PeakSurcharge.Should().Be(10_000);
        fee.PeakLines.Should().ContainSingle().Which.Multiplier.Should().Be(1.23m);
    }

    /// <summary>Null windows and an empty list mean the same: no surcharge.</summary>
    [Fact]
    public void NullWindows_EqualEmptyWindows()
    {
        var withNull = Run(Vn(23, 17, 0), Vn(23, 19, 0), null);
        var withEmpty = Run(Vn(23, 17, 0), Vn(23, 19, 0), []);

        withNull.Total.Should().Be(40_000);
        withEmpty.Total.Should().Be(withNull.Total);
        withNull.PeakLines.Should().BeEmpty();
    }

    /// <summary>The lot cap: missing (below 1) means the absolute 1.5; above it is cut to 1.5; otherwise used as sent.</summary>
    /// <param name="cap">Cap passed in.</param>
    /// <param name="expectedMultiplier">Multiplier that must be applied to a window sent as x1.5.</param>
    [Theory]
    [InlineData(0.5, 1.5)]
    [InlineData(0.0, 1.5)]
    [InlineData(3.0, 1.5)]
    [InlineData(1.3, 1.3)]
    [InlineData(1.299, 1.3)]
    public void LotCap_Normalisation(double cap, double expectedMultiplier)
    {
        var fee = Run(Vn(23, 17, 0), Vn(23, 19, 0), [Window("17:00", "19:00", Weekdays, 1.5m)], cap: (decimal)cap);

        fee.PeakLines.Should().ContainSingle().Which.Multiplier.Should().Be((decimal)expectedMultiplier);
    }

    /// <summary>A nearly-full multiplier of 0 or less means 1.0; above the cap is cut to it.</summary>
    /// <param name="occupancy">Nearly-full multiplier.</param>
    /// <param name="cap">Cap.</param>
    /// <param name="expectedSurcharge">Expected surcharge for 17:00-19:00 with no window.</param>
    [Theory]
    [InlineData(0.0, 1.5, 0)]
    [InlineData(-2.0, 1.5, 0)]
    [InlineData(0.9, 1.5, 0)]
    [InlineData(1.5, 1.3, 12_000)]
    public void OccupancyMultiplier_Normalisation(double occupancy, double cap, long expectedSurcharge)
    {
        var fee = Run(Vn(23, 17, 0), Vn(23, 19, 0), null, occupancy: (decimal)occupancy, cap: (decimal)cap);

        fee.PeakSurcharge.Should().Be(expectedSurcharge);
    }

    /// <summary>An exit that is not after the entry gives the all-zero breakdown.</summary>
    /// <param name="offsetMinutes">Exit minus entry in minutes.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    public void ExitNotAfterEntry_ReturnsZero(int offsetMinutes)
    {
        var entry = Vn(23, 17, 0);

        var fee = Run(entry, entry.AddMinutes(offsetMinutes), [K1]);

        fee.Should().BeEquivalentTo(FeeBreakdown.Zero);
        fee.Total.Should().Be(0);
    }

    /// <summary>Unspecified and Local kinds describe the same instant as UTC.</summary>
    [Fact]
    public void DateTimeKinds_AreNormalisedToUtc()
    {
        var entry = Vn(23, 16, 45);
        var exit = Vn(23, 18, 45);
        var expected = Run(entry, exit, [K1]);

        var unspecified = Run(DateTime.SpecifyKind(entry, DateTimeKind.Unspecified), DateTime.SpecifyKind(exit, DateTimeKind.Unspecified), [K1]);
        var local = Run(entry.ToLocalTime(), exit.ToLocalTime(), [K1]);

        unspecified.Total.Should().Be(expected.Total);
        local.Total.Should().Be(expected.Total);
        local.PeakLines.Single().WindowStartUtc.Kind.Should().Be(DateTimeKind.Utc);
    }

    /// <summary>Non-positive minute settings and negative prices fall back to the defaults; a price of 0 stays 0.</summary>
    [Fact]
    public void TariffSettings_FallbackAndFreePrices()
    {
        var entry = Vn(23, 10, 0);
        var exit = entry.AddMinutes(100);

        var fallback = SegmentedFeeCalculator.Calculate(
            entry, exit,
            TariffSpec.Default with { RoundingMinutes = 0, FirstBlockMinutes = -1, ExtendedBlockMinutes = 0, FirstBlockPrice = -1, HourlyPrice = -5, ExtendedBlockPrice = -1, OvernightFee = -1 },
            null, 1.0m, 1.5m);
        var free = SegmentedFeeCalculator.Calculate(
            entry, exit, TariffSpec.Default with { FirstBlockPrice = 0 }, null, 1.0m, 1.5m);

        fallback.BilledMinutes.Should().Be(105);
        fallback.BaseTimeFee.Should().Be(40_000);
        free.BaseTimeFee.Should().Be(10_000);
    }

    /// <summary>Grace: within it everything is 0 even across the overnight window; after it grace has no effect.</summary>
    [Fact]
    public void Grace_ZeroInsideIncludingOvernight_NoEffectAfter()
    {
        var entry = Vn(23, 21, 55);

        var inside = Run(entry, entry.AddMinutes(10), [K1], grace: true);
        var noGrace = Run(entry, entry.AddMinutes(10), [K1], grace: false);
        var after = Run(entry, entry.AddMinutes(16), [K1], grace: true);

        inside.GraceApplied.Should().BeTrue();
        inside.Total.Should().Be(0);
        inside.OvernightFee.Should().Be(0);
        inside.Blocks.Should().BeEmpty();
        noGrace.Total.Should().Be(80_000);
        after.Total.Should().Be(Run(entry, entry.AddMinutes(16), [K1], grace: false).Total);
        after.GraceApplied.Should().BeFalse();
    }

    /// <summary>A custom grace length is used as given.</summary>
    [Fact]
    public void Grace_CustomMinutes()
    {
        var entry = Vn(23, 10, 0);
        var tariff = TariffSpec.Default with { GraceEnabled = true, GraceMinutes = 30 };

        SegmentedFeeCalculator.Calculate(entry, entry.AddMinutes(30), tariff, null, 1.0m, 1.5m).Total.Should().Be(0);
        SegmentedFeeCalculator.Calculate(entry, entry.AddMinutes(31), tariff, null, 1.0m, 1.5m).Total.Should().Be(30_000);
    }

    /// <summary>Overnight periods are counted on the real times in Vietnam time, as before.</summary>
    /// <param name="hour">Entry hour (Vietnam).</param>
    /// <param name="minute">Entry minute.</param>
    /// <param name="stayMinutes">Stay length.</param>
    /// <param name="expected">Expected periods.</param>
    [Theory]
    [InlineData(20, 0, 120, 0)]
    [InlineData(21, 0, 120, 1)]
    [InlineData(5, 30, 60, 1)]
    [InlineData(20, 0, 36 * 60, 2)]
    public void CountOvernightPeriods_MatchesTheOldAlgorithm(int hour, int minute, int stayMinutes, int expected)
    {
        var entry = Vn(23, hour, minute);

        SegmentedFeeCalculator.CountOvernightPeriods(entry, entry.AddMinutes(stayMinutes), new TimeOnly(22, 0), new TimeOnly(6, 0))
            .Should().Be(expected);
        SegmentedFeeCalculator.CountOvernightPeriods(entry, entry, new TimeOnly(22, 0), new TimeOnly(6, 0)).Should().Be(0);
    }

    /// <summary>
    /// A 31-day stay with ten windows is computed in under 50 ms (linear algorithm). The best of three runs is used
    /// so a busy machine running the whole suite in parallel does not make the test flaky.
    /// </summary>
    [Fact]
    public void Performance_ThirtyOneDays_TenWindows_UnderFiftyMilliseconds()
    {
        var windows = Enumerable.Range(0, 10)
            .Select(i => Window($"{6 + i:00}:00", $"{6 + i:00}:45", [1, 2, 3, 4, 5, 6, 7], 1.1m + i * 0.03m))
            .ToList();
        var entry = Vn(2, 8, 0);
        var exit = entry.AddDays(31);
        _ = Run(entry, entry.AddHours(5), windows);

        var best = long.MaxValue;
        long total = 0;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var watch = Stopwatch.StartNew();
            var fee = Run(entry, exit, windows);
            watch.Stop();
            total = fee.Total;
            best = Math.Min(best, watch.ElapsedMilliseconds);
        }

        total.Should().BeGreaterThan(0);
        best.Should().BeLessThan(50);
    }
}
