using System.Diagnostics;
using FluentAssertions;
using SmartParking.Shared.Pricing;
using static SmartParking.Booking.Tests.Pricing.SegmentedPricingCases;

namespace SmartParking.Booking.Tests.Pricing;

/// <summary>
/// SEC-SEG-01 / SEC-SEG-07: the calculator's cost is bounded and it never throws for extreme instants. Peak windows are
/// evaluated on at most <see cref="SegmentedFeeCalculator.MaxBilledMinutes"/> minutes; the base and overnight fees
/// still count the whole stay (up to <see cref="SegmentedFeeCalculator.MaxStayMinutes"/>).
/// </summary>
public class SegmentedFeeCalculatorBoundsTests
{
    private static readonly PeakWindowSpec[] EveryDay =
        [Window("17:00", "19:00", [1, 2, 3, 4, 5, 6, 7], 1.2m), Window("07:00", "09:00", [1, 2, 3, 4, 5, 6, 7], 1.3m)];

    /// <summary>
    /// Base fee of the default tariff for a billed length, by the SRS formula.
    /// </summary>
    /// <param name="billed">Billed minutes (above 24 h).</param>
    /// <returns>The base fee.</returns>
    private static long DefaultBaseFee(long billed) => 260_000 + (billed - 1440 + 719) / 720 * 75_000;

    /// <summary>The extreme instants (every kind) give a sane breakdown instead of an exception.</summary>
    /// <param name="kind">Kind given to both instants.</param>
    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Local)]
    [Trait("Category", "Performance")]
    public void MinValueToMaxValue_DoesNotThrow_AndIsCapped(DateTimeKind kind)
    {
        var entry = DateTime.SpecifyKind(DateTime.MinValue, kind);
        var exit = DateTime.SpecifyKind(DateTime.MaxValue, kind);
        var watch = Stopwatch.StartNew();

        var act = () => SegmentedFeeCalculator.Calculate(entry, exit, TariffSpec.Default, EveryDay, 1.5m);

        var fee = act.Should().NotThrow().Subject;
        watch.Stop();
        fee.RawMinutes.Should().Be(SegmentedFeeCalculator.MaxStayMinutes);
        fee.BaseTimeFee.Should().Be(DefaultBaseFee(fee.BilledMinutes));
        fee.Blocks.Sum(b => b.Price).Should().Be(fee.BaseTimeFee);
        fee.Total.Should().Be(fee.BaseTimeFee + fee.PeakSurcharge + fee.OvernightFee);
        fee.SurchargeBasisMinutes.Should().BeLessThanOrEqualTo(SegmentedFeeCalculator.MaxBilledMinutes);
        watch.ElapsedMilliseconds.Should().BeLessThan(2_000);
    }

    /// <summary>Both instants at the same end of the range, or reversed, never throw.</summary>
    [Fact]
    public void EdgeInstants_NeverThrow()
    {
        var cases = new (DateTime Entry, DateTime Exit)[]
        {
            (DateTime.MaxValue.AddMinutes(-30), DateTime.MaxValue),
            (DateTime.MinValue, DateTime.MinValue.AddMinutes(30)),
            (DateTime.MaxValue, DateTime.MinValue),
            (DateTime.MinValue, DateTime.MinValue)
        };

        foreach (var (entry, exit) in cases)
        {
            var act = () => SegmentedFeeCalculator.Calculate(entry, exit, TariffSpec.Default, EveryDay, 1.5m);
            act.Should().NotThrow();
            var overnight = () => SegmentedFeeCalculator.CountOvernightPeriods(entry, exit, new TimeOnly(22, 0), new TimeOnly(6, 0));
            overnight.Should().NotThrow();
        }
    }

    /// <summary>
    /// A stay beyond the evaluation cap: the surcharge equals the one of a stay ending at the cap (no window after it
    /// is evaluated), the base fee counts the whole stay, and the block list stays short.
    /// </summary>
    [Fact]
    public void BeyondTheCap_PeakStopsAtTheCap_BaseFeeCountsTheWholeStay()
    {
        var entry = Vn(23, 8, 0);
        var cap = SegmentedFeeCalculator.MaxBilledMinutes;

        var atCap = SegmentedFeeCalculator.Calculate(entry, entry.AddMinutes(cap), TariffSpec.Default, EveryDay, 1.5m);
        var twoYears = SegmentedFeeCalculator.Calculate(entry, entry.AddDays(730), TariffSpec.Default, EveryDay, 1.5m);

        twoYears.PeakSurcharge.Should().Be(atCap.PeakSurcharge);
        twoYears.BilledMinutes.Should().Be(730 * 1440);
        twoYears.BaseTimeFee.Should().Be(DefaultBaseFee(730 * 1440));
        twoYears.Blocks.Sum(b => b.Price).Should().Be(twoYears.BaseTimeFee);
        twoYears.Blocks.Count.Should().BeLessThan(1_000);
        twoYears.Blocks[^1].EndUtc.Should().Be(entry.AddDays(730));
        twoYears.OvernightPeriods.Should().Be(730);
        twoYears.Total.Should().BeGreaterThan(atCap.Total);
    }

    /// <summary>
    /// A 2-year stay is computed in under 200 ms with bounded memory (16 bytes per evaluated minute). The best of three
    /// runs is timed so a busy test machine (all suites run in parallel) does not make the check flaky.
    /// </summary>
    [Fact]
    [Trait("Category", "Performance")]
    public void TwoYears_IsFast_AndMemoryIsBounded()
    {
        var entry = Vn(23, 8, 0);
        _ = SegmentedFeeCalculator.Calculate(entry, entry.AddDays(2), TariffSpec.Default, EveryDay, 1.5m);

        var best = long.MaxValue;
        var allocated = long.MaxValue;
        FeeBreakdown? fee = null;
        for (var run = 0; run < 3; run++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            fee = SegmentedFeeCalculator.Calculate(entry, entry.AddDays(730), TariffSpec.Default, EveryDay, 1.5m);
            watch.Stop();
            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
            best = Math.Min(best, watch.ElapsedMilliseconds);
        }

        fee!.Total.Should().BeGreaterThan(0);
        best.Should().BeLessThan(200);
        allocated.Should().BeLessThan(64L * 1024 * 1024);
    }
}
