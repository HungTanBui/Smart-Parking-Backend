using FluentAssertions;
using SmartParking.Session.Domain.ValueObjects;
using Xunit;

namespace SmartParking.Session.Tests.Domain;

/// <summary>
/// Functional unit tests for edge cases and boundary conditions in the Session fee calculator.
/// </summary>
public class ParkingSessionEdgeCaseTests
{
    /// <summary>
    /// Tests that SessionFeeCalculator calculates 24h fee + extended 12h block + overnight surcharge for 30h parking.
    /// </summary>
    [Fact]
    public void SessionFeeCalculator_Beyond24Hours_CalculatesExtendedBlockAndOvernightFee()
    {
        // Arrange
        var pricing = SessionPricingSnapshot.Default;
        var entry = new DateTime(2026, 10, 20, 8, 0, 0, DateTimeKind.Utc); // 15:00 VN time
        // 24h + 6 hours = 30 hours (1800 minutes) -> fee24h (260,000) + 1 extra 12h block (75,000) + 1 overnight (50,000)
        var exit = entry.AddHours(30);

        // Act
        var result = SessionFeeCalculator.Calculate(entry, exit, pricing);

        // Assert
        result.TotalMinutes.Should().Be(1800);
        result.FeeVnd.Should().Be(385_000);
        result.FormattedDuration.Should().Be("30h 00m");
    }

    /// <summary>
    /// Tests that SessionFeeCalculator dynamically respects custom extended block price and minutes from the pricing policy.
    /// </summary>
    [Fact]
    public void SessionFeeCalculator_WithCustomExtendedBlock_CalculatesCorrectly()
    {
        // Arrange: custom 6-hour (360 min) extended block with 40,000 VND price, 0 overnight fee
        var pricing = new SessionPricingSnapshot(
            GraceMinutes: 15,
            RoundingMinutes: 15,
            FirstBlockMinutes: 90,
            FirstBlockPriceVnd: 30_000,
            HourlyPriceVnd: 10_000,
            OvernightFeeVnd: 0,
            ExtendedBlockMinutes: 360,
            ExtendedBlockPriceVnd: 40_000);

        var entry = new DateTime(2026, 10, 20, 8, 0, 0, DateTimeKind.Utc);
        // 24h + 5 hours = 29 hours (1740 minutes) -> fee24h (260,000) + 1 extra 6h block (40,000) = 300,000 VND
        var exit = entry.AddHours(29);

        // Act
        var result = SessionFeeCalculator.Calculate(entry, exit, pricing);

        // Assert
        result.TotalMinutes.Should().Be(1740);
        result.FeeVnd.Should().Be(300_000);
    }

    /// <summary>
    /// Tests that daytime parking does not incur any overnight surcharge.
    /// </summary>
    [Fact]
    public void SessionFeeCalculator_DaytimeOnly_DoesNotChargeOvernight()
    {
        // Arrange: 08:00 VN (01:00 UTC) to 17:00 VN (10:00 UTC) = 9 hours (540 mins)
        var pricing = SessionPricingSnapshot.Default;
        var entry = new DateTime(2026, 10, 20, 1, 0, 0, DateTimeKind.Utc);
        var exit = entry.AddHours(9);

        // Act
        var result = SessionFeeCalculator.Calculate(entry, exit, pricing);

        // Assert: 90 mins (30k) + 7.5h (ceil to 8h * 10k = 80k) = 110,000 VND, overnight = 0
        result.FeeVnd.Should().Be(110_000);
    }

    /// <summary>
    /// Tests that parking across overnight window charges base hourly fee plus overnight fee.
    /// </summary>
    [Fact]
    public void SessionFeeCalculator_OvernightOnly_CalculatesBasePlusOvernightFee()
    {
        // Arrange: 23:00 VN (16:00 UTC) to 05:00 VN next day (22:00 UTC) = 6 hours (360 mins)
        var pricing = SessionPricingSnapshot.Default;
        var entry = new DateTime(2026, 10, 20, 16, 0, 0, DateTimeKind.Utc);
        var exit = entry.AddHours(6);

        // Act
        var result = SessionFeeCalculator.Calculate(entry, exit, pricing);

        // Assert: 90 mins (30k) + 4.5h (ceil to 5h * 10k = 50k) = 80k base + 50k overnight = 130,000 VND
        result.FeeVnd.Should().Be(130_000);
    }

    /// <summary>
    /// Tests that zero minute settings fall back to defaults (no division by zero) while a zero price stays free.
    /// </summary>
    [Fact]
    public void SessionFeeCalculator_WithZeroTariffValues_UsesMinuteFallbacksAndKeepsFreePrices()
    {
        // Arrange: minutes 0 -> defaults (15 rounding, 90 first block); first block price 0 stays free
        var invalidPricing = new SessionPricingSnapshot(
            GraceMinutes: 0,
            RoundingMinutes: 0,
            FirstBlockMinutes: 0,
            FirstBlockPriceVnd: 0,
            HourlyPriceVnd: 10_000,
            OvernightFeeVnd: 0);

        var entry = new DateTime(2026, 10, 20, 1, 0, 0, DateTimeKind.Utc); // 08:00 VN daytime
        var exit = entry.AddMinutes(120);

        // Act
        var result = SessionFeeCalculator.Calculate(entry, exit, invalidPricing);

        // Assert: free 90-minute default first block + 1 started hour; without the minute fallback it would be 2 hours
        result.FeeVnd.Should().Be(10_000);
    }
}
