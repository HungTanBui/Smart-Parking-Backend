using FluentAssertions;
using SmartParking.Booking.Domain.ValueObjects;
using SmartParking.Shared.Pricing;

namespace SmartParking.Booking.Tests.Domain;

/// <summary>
/// Unit tests for ReservationFeeCalculator calculating 100% upfront parking fee.
/// </summary>
public class ReservationFeeCalculatorTests
{
    private readonly PricingTerms _defaultPricing = PricingTerms.Default;

    /// <summary>
    /// Prices a booking and returns raw minutes, total and duration text, the shape these tests assert on.
    /// </summary>
    /// <param name="start">Start, UTC.</param>
    /// <param name="end">End, UTC.</param>
    /// <param name="pricing">Pricing terms.</param>
    /// <returns>Raw minutes, total in VND and "HHh MMm".</returns>
    private static (int Minutes, long Amount, string Duration) Calc(DateTime start, DateTime end, PricingTerms pricing)
    {
        var fee = ReservationFeeCalculator.CalculateDetailed(start, end, pricing);
        return (fee.RawMinutes, fee.Total, SegmentedFeeCalculator.FormatDuration(fee.RawMinutes));
    }

    [Fact]
    public void Calculate_WhenEndTimeBeforeOrEqualStartTime_ShouldReturnZero()
    {
        // Arrange
        var start = new DateTime(2026, 11, 4, 8, 0, 0, DateTimeKind.Utc);
        var end = start.AddHours(-1);

        // Act
        var (minutes, amount, duration) = Calc(start, end, _defaultPricing);

        // Assert
        minutes.Should().Be(0);
        amount.Should().Be(0);
        duration.Should().Be("00h 00m");
    }

    [Fact]
    public void Calculate_WhenDurationWithinFirstBlock_ShouldChargeFirstBlockPriceOnly()
    {
        // Arrange: 90 minutes
        var start = new DateTime(2026, 11, 4, 8, 0, 0, DateTimeKind.Utc);
        var end = start.AddMinutes(90);

        // Act
        var (minutes, amount, duration) = Calc(start, end, _defaultPricing);

        // Assert
        minutes.Should().Be(90);
        amount.Should().Be(30_000L);
        duration.Should().Be("01h 30m");
    }

    [Fact]
    public void Calculate_WhenDurationExceedsFirstBlock_ShouldChargeAdditionalHourlyPrice()
    {
        // Arrange: 150 minutes (90m first block + 60m extra hour)
        var start = new DateTime(2026, 11, 4, 8, 0, 0, DateTimeKind.Utc);
        var end = start.AddMinutes(150);

        // Act
        var (minutes, amount, duration) = Calc(start, end, _defaultPricing);

        // Assert
        minutes.Should().Be(150);
        amount.Should().Be(30_000L + 10_000L);
        duration.Should().Be("02h 30m");
    }

    [Fact]
    public void Calculate_WhenOvernightPeriodIntersected_ShouldIncludeOvernightFee()
    {
        // 21:00 to 07:00 VN = 14:00 to 00:00 UTC
        var start = new DateTime(2026, 11, 4, 14, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc);

        var (minutes, amount, duration) = Calc(start, end, _defaultPricing);

        minutes.Should().Be(600);
        // Base duration: 90 min (30k) + 9 hrs (90k) = 120k + overnight fee 50k = 170k
        amount.Should().Be(170_000L);
        duration.Should().Be("10h 00m");
    }

    [Fact]
    public void Calculate_WhenExceeds24Hours_ShouldCalculateExtendedBlocks()
    {
        var start = new DateTime(2026, 11, 4, 8, 0, 0, DateTimeKind.Utc);
        var end = start.AddHours(36); // 2160 minutes

        var (minutes, amount, duration) = Calc(start, end, _defaultPricing);

        minutes.Should().Be(2160);
        amount.Should().BeGreaterThan(0);
        duration.Should().Be("36h 00m");
    }

    [Fact]
    public void Calculate_WithCustomAndFallbackPricing_ShouldUseFallbacks()
    {
        var zeroPricing = _defaultPricing with
        {
            RoundingMinutes = 0,
            FirstBlockMinutes = 0,
            FirstBlockPrice = -1,
            HourlyPrice = -1,
            ExtendedBlockMinutes = -1,
            ExtendedBlockPrice = -1,
            OvernightStart = new TimeOnly(1, 0),
            OvernightEnd = new TimeOnly(5, 0),
            OvernightFee = -1
        };

        var start = new DateTime(2026, 11, 4, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddHours(2);

        var (minutes, amount, _) = Calc(start, end, zeroPricing);

        minutes.Should().Be(120);
        amount.Should().BeGreaterThan(0);
    }

    [Fact]
    public void CountOvernightPeriods_WhenEndTimeBeforeStart_ShouldReturnZero()
    {
        var start = new DateTime(2026, 11, 4, 8, 0, 0, DateTimeKind.Utc);
        var end = start.AddHours(-1);

        var count = SegmentedFeeCalculator.CountOvernightPeriods(start, end, new TimeOnly(21, 0), new TimeOnly(7, 0));
        count.Should().Be(0);
    }
}
