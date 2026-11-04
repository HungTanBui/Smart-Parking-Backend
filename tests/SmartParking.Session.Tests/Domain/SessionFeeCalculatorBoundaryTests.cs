using FluentAssertions;
using SmartParking.Session.Domain.ValueObjects;
using Xunit;

namespace SmartParking.Session.Tests.Domain;

/// <summary>
/// Boundary tests for US-6.1 (free grace period, block pricing, overnight fee 22:00-06:00 Vietnam time).
/// Times are written in Vietnam time and converted to UTC, because the overnight window is local.
/// </summary>
public class SessionFeeCalculatorBoundaryTests
{
    private static DateTime Vn(int day, int hour, int minute = 0) =>
        new DateTime(2026, 10, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);

    private static long Fee(DateTime entryUtc, DateTime exitUtc, SessionPricingSnapshot? pricing = null) =>
        SessionFeeCalculator.Calculate(entryUtc, exitUtc, pricing ?? SessionPricingSnapshot.Default).FeeVnd;

    // Daytime stays (08:00 Vietnam time), default tariff: grace 15, rounding 15, first block 90 min 30k, 10k per started hour.
    [Theory]
    [InlineData(1, 0)]
    [InlineData(15, 0)]          // last free minute
    [InlineData(16, 30_000)]     // rounded to 30 min, charged from the first minute
    [InlineData(90, 30_000)]     // whole first block
    [InlineData(91, 40_000)]     // rounded to 105 min: first block + 1 started hour
    [InlineData(150, 40_000)]    // first block + exactly 1 hour
    [InlineData(151, 50_000)]    // rounded to 165 min: first block + 2 started hours
    public void Calculate_DaytimeStay_AppliesGraceRoundingAndBlocks(int minutes, long expectedFee)
    {
        var entry = Vn(20, 8);

        Fee(entry, entry.AddMinutes(minutes)).Should().Be(expectedFee);
    }

    [Fact]
    public void Calculate_SecondsPastGrace_CountAsAStartedMinute()
    {
        var entry = Vn(20, 8);

        Fee(entry, entry.AddMinutes(15).AddSeconds(1)).Should().Be(30_000);
    }

    [Fact]
    public void Calculate_Exactly24Hours_IsTheDailyFeePlusOneNight()
    {
        var entry = Vn(20, 8);

        // 30k + 23 hours x 10k = 260k, plus one overnight window (22:00-06:00) = 310k
        Fee(entry, entry.AddHours(24)).Should().Be(310_000);
    }

    [Fact]
    public void Calculate_OneMinuteOver24Hours_StartsAnExtendedBlock()
    {
        var entry = Vn(20, 8);

        // 260k + one started 12-hour block (75k) + one night (50k)
        Fee(entry, entry.AddHours(24).AddMinutes(1)).Should().Be(385_000);
    }

    [Fact]
    public void Calculate_TwoNights_ChargesTheOvernightFeeTwice()
    {
        // 20:00 day 1 -> 08:00 day 3 = 36 h: 260k + one 12-hour block (75k) + two nights (100k)
        Fee(Vn(20, 20), Vn(22, 8)).Should().Be(435_000);
    }

    [Theory]
    [InlineData(21, 30, 22, 0, 30_000)]   // leaves exactly when the night starts: no overnight fee
    [InlineData(6, 0, 6, 30, 30_000)]     // arrives exactly when the night ends: no overnight fee
    [InlineData(22, 0, 22, 30, 80_000)]   // inside the night window
    [InlineData(21, 50, 22, 10, 80_000)]  // crosses 22:00
    [InlineData(5, 45, 6, 15, 80_000)]    // crosses 06:00
    public void Calculate_AroundTheOvernightWindowEdges_ChargesOnlyRealOverlap(
        int entryHour, int entryMinute, int exitHour, int exitMinute, long expectedFee)
    {
        Fee(Vn(20, entryHour, entryMinute), Vn(20, exitHour, exitMinute)).Should().Be(expectedFee);
    }

    [Fact]
    public void Calculate_WithinGraceAtNight_IsFree()
    {
        var entry = Vn(20, 23);

        Fee(entry, entry.AddMinutes(10)).Should().Be(0);
    }

    [Theory]
    [InlineData(0, 30, 1, 30, 80_000)]   // overlaps 01:00-05:00
    [InlineData(5, 0, 6, 0, 30_000)]     // starts exactly at the window end
    [InlineData(22, 0, 23, 0, 30_000)]   // default night hours but outside this lot's window
    public void Calculate_WithWindowThatDoesNotCrossMidnight_UsesTheLotWindow(
        int entryHour, int entryMinute, int exitHour, int exitMinute, long expectedFee)
    {
        var pricing = SessionPricingSnapshot.Default with { OvernightStart = "01:00", OvernightEnd = "05:00" };

        Fee(Vn(20, entryHour, entryMinute), Vn(20, exitHour, exitMinute), pricing).Should().Be(expectedFee);
    }

    // A lot owner may set any price to 0 (PARKING_LOT_API_CONTRACT: 0..1 000 000 000 VND); 0 must mean free.
    [Fact]
    public void Calculate_WithAllPricesZero_IsFreeEvenOverNightsAndBeyond24Hours()
    {
        var free = SessionPricingSnapshot.Default with
        {
            FirstBlockPriceVnd = 0,
            HourlyPriceVnd = 0,
            ExtendedBlockPriceVnd = 0,
            OvernightFeeVnd = 0
        };

        Fee(Vn(20, 20), Vn(22, 8), free).Should().Be(0);
    }

    [Theory]
    [InlineData(45, 0)]          // free first block
    [InlineData(91, 10_000)]     // only the started hour is charged
    public void Calculate_WithFreeFirstBlock_ChargesOnlyHoursAfterIt(int minutes, long expectedFee)
    {
        var pricing = SessionPricingSnapshot.Default with { FirstBlockPriceVnd = 0 };
        var entry = Vn(20, 8);

        Fee(entry, entry.AddMinutes(minutes), pricing).Should().Be(expectedFee);
    }

    [Fact]
    public void Calculate_WithFreeHourlyPrice_ChargesOnlyTheFirstBlock()
    {
        var pricing = SessionPricingSnapshot.Default with { HourlyPriceVnd = 0 };
        var entry = Vn(20, 8);

        Fee(entry, entry.AddHours(9), pricing).Should().Be(30_000);
    }

    [Fact]
    public void Calculate_WithFreeExtendedBlock_ChargesOnlyTheFirst24HoursAndNights()
    {
        var pricing = SessionPricingSnapshot.Default with { ExtendedBlockPriceVnd = 0 };
        var entry = Vn(20, 8);

        Fee(entry, entry.AddHours(30), pricing).Should().Be(310_000);
    }

    [Fact]
    public void Calculate_WithNegativePrices_FallsBackToTheDefaultTariff()
    {
        var broken = SessionPricingSnapshot.Default with
        {
            FirstBlockPriceVnd = -1,
            HourlyPriceVnd = -1,
            ExtendedBlockPriceVnd = -1,
            OvernightFeeVnd = -1
        };

        Fee(Vn(20, 8), Vn(21, 8).AddMinutes(1), broken).Should().Be(385_000);
    }

    [Fact]
    public void Calculate_WithNonPositiveMinuteSettings_UsesDefaultsInsteadOfDividingByZero()
    {
        var broken = SessionPricingSnapshot.Default with
        {
            RoundingMinutes = 0,
            FirstBlockMinutes = 0,
            ExtendedBlockMinutes = -5
        };

        Fee(Vn(20, 8), Vn(21, 14), broken).Should().Be(385_000);
    }

    [Fact]
    public void Calculate_WithEmptyOvernightWindow_NeverChargesTheNightFee()
    {
        // Parking rejects equal start and end; if it ever arrives, the window is empty rather than all day.
        var pricing = SessionPricingSnapshot.Default with { OvernightStart = "22:00", OvernightEnd = "22:00" };

        Fee(Vn(20, 21, 30), Vn(20, 22, 30), pricing).Should().Be(30_000);
    }

    [Fact]
    public void Mapper_KeepsZeroPrices_AndUsesDefaultsOnlyForNegativePricesAndMissingSettings()
    {
        var free = SmartParking.Session.Infrastructure.GrpcClients.SessionPricingSnapshotMapper.FromTariff(
            15, 15, 90, 0, 0, 0, 720, 0, "22:00", "06:00");

        free.FirstBlockPriceVnd.Should().Be(0);
        free.HourlyPriceVnd.Should().Be(0);
        free.OvernightFeeVnd.Should().Be(0);
        free.ExtendedBlockPriceVnd.Should().Be(0);

        var broken = SmartParking.Session.Infrastructure.GrpcClients.SessionPricingSnapshotMapper.FromTariff(
            0, 0, 0, -1, -1, -1, 0, -1, "", null);

        broken.Should().Be(SessionPricingSnapshot.Default);
    }

    [Fact]
    public void Calculate_WithExitBeforeEntry_IsFree()
    {
        var entry = Vn(20, 8);

        Fee(entry, entry.AddMinutes(-30)).Should().Be(0);
    }
}
