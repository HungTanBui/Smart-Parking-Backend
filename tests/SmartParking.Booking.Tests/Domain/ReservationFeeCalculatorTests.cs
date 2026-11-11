using FluentAssertions;
using SmartParking.Booking.Domain.ValueObjects;
using Xunit;

namespace SmartParking.Booking.Tests.Domain;

/// <summary>
/// Unit tests for ReservationFeeCalculator calculating 100% upfront parking fee.
/// </summary>
public class ReservationFeeCalculatorTests
{
    private readonly PricingTerms _defaultPricing = PricingTerms.Default;

    [Fact]
    public void Calculate_WhenEndTimeBeforeOrEqualStartTime_ShouldReturnZero()
    {
        // Arrange
        var start = new DateTime(2026, 11, 4, 8, 0, 0, DateTimeKind.Utc);
        var end = start.AddHours(-1);

        // Act
        var (minutes, amount, duration) = ReservationFeeCalculator.Calculate(start, end, _defaultPricing);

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
        var (minutes, amount, duration) = ReservationFeeCalculator.Calculate(start, end, _defaultPricing);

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
        var (minutes, amount, duration) = ReservationFeeCalculator.Calculate(start, end, _defaultPricing);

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

        var (minutes, amount, duration) = ReservationFeeCalculator.Calculate(start, end, _defaultPricing);

        minutes.Should().Be(600);
        // Base duration: 90 min (30k) + 9 hrs (90k) = 120k + overnight fee 50k = 170k
        amount.Should().Be(170_000L);
        duration.Should().Be("10h 00m");
    }
}
