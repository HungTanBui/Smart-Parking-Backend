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
    /// Tests that SessionFeeCalculator calculates overnight fee for parking durations exceeding 24 hours.
    /// </summary>
    [Fact]
    public void SessionFeeCalculator_Beyond24Hours_CalculatesOvernightFee()
    {
        // Arrange
        var pricing = SessionPricingSnapshot.Default;
        var entry = new DateTime(2026, 10, 20, 8, 0, 0, DateTimeKind.Utc);
        // 24h + 6 hours = 30 hours (1800 minutes) -> fee24h + 1 extra 12h block (75,000 VND)
        var exit = entry.AddHours(30);

        // Act
        var result = SessionFeeCalculator.Calculate(entry, exit, pricing);

        // Assert
        result.TotalMinutes.Should().Be(1800);
        result.FeeVnd.Should().Be(335_000);
        result.FormattedDuration.Should().Be("30h 00m");
    }

    /// <summary>
    /// Tests that SessionFeeCalculator safely handles non-positive pricing fields with default fallbacks.
    /// </summary>
    [Fact]
    public void SessionFeeCalculator_WithZeroOrNegativeTariffValues_UsesFallbacks()
    {
        // Arrange
        var invalidPricing = new SessionPricingSnapshot(
            GraceMinutes: 0,
            RoundingMinutes: 0,
            FirstBlockMinutes: 0,
            FirstBlockPriceVnd: 0,
            HourlyPriceVnd: 0,
            OvernightFeeVnd: 0);

        var entry = DateTime.UtcNow;
        var exit = entry.AddMinutes(45);

        // Act
        var result = SessionFeeCalculator.Calculate(entry, exit, invalidPricing);

        // Assert
        result.FeeVnd.Should().Be(30_000); // Falls back to default first block price
    }
}
