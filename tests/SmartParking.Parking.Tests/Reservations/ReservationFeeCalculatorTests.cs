using FluentAssertions;
using SmartParking.Parking.Domain.ValueObjects;
using Xunit;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Unit tests for ReservationFeeCalculator calculating 100% upfront parking fee according to SRS 3.5.1.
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
        // Arrange: 15:00 to 16:30 Vietnam time (08:00 to 09:30 UTC), 90 minutes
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
        // Arrange: 15:00 to 17:30 Vietnam time (08:00 to 10:30 UTC), 150 minutes (90m first block + 60m extra hour)
        var start = new DateTime(2026, 11, 4, 8, 0, 0, DateTimeKind.Utc);
        var end = start.AddMinutes(150);

        // Act
        var (minutes, amount, duration) = ReservationFeeCalculator.Calculate(start, end, _defaultPricing);

        // Assert
        minutes.Should().Be(150);
        amount.Should().Be(40_000L); // 30,000 + 1 * 10,000
        duration.Should().Be("02h 30m");
    }

    [Fact]
    public void Calculate_WhenDurationCrossesOvernightPeriod_ShouldAddOvernightSurcharge()
    {
        // Arrange: 21:00 to 23:00 Vietnam time (14:00 to 16:00 UTC), 120 minutes
        // Crosses 22:00 (overnight start)
        var start = new DateTime(2026, 11, 4, 14, 0, 0, DateTimeKind.Utc);
        var end = start.AddMinutes(120);

        // Act
        var (minutes, amount, duration) = ReservationFeeCalculator.Calculate(start, end, _defaultPricing);

        // Assert
        // Base: 90m first block (30,000) + 30m rounded up to 1 hour (10,000) = 40,000
        // Overnight fee = 50,000
        // Total = 90,000
        minutes.Should().Be(120);
        amount.Should().Be(90_000L);
        duration.Should().Be("02h 00m");
    }

    [Fact]
    public void Calculate_WhenDurationExceeds24Hours_ShouldApplyExtendedBlocks()
    {
        // Arrange: 30 hours (1800 minutes) from 15:00 Day 1 to 21:00 Day 2 Vietnam time
        var start = new DateTime(2026, 11, 4, 8, 0, 0, DateTimeKind.Utc);
        var end = start.AddHours(30);

        // Act
        var (minutes, amount, _) = ReservationFeeCalculator.Calculate(start, end, _defaultPricing);

        // Assert
        // 24h fee: 30,000 + 23 * 10,000 = 260,000
        // Extra 6 hours (360 mins) => 1 extended block of 720m = 75,000
        // Base duration fee = 335,000
        // Overnight periods: 1 night crossed (22:00 to 06:00) => +50,000
        // Total = 385,000
        minutes.Should().Be(1800);
        amount.Should().Be(385_000L);
    }
}

