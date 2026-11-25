using FluentAssertions;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Tests;

/// <summary>
/// Functional unit tests for license plate normalization and parking fee calculation in Session service.
/// </summary>
public class ParkingSessionDomainTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("51k-882.99", "51K88299")]
    public void LicensePlateNormalizer_Normalize_CoversAllBranches(string? input, string expected)
    {
        LicensePlateNormalizer.Normalize(input).Should().Be(expected);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("51K-882.99", "51K-882.99")]
    [InlineData("51k88299", "51K-882.99")]
    [InlineData("30A1234", "30A-1234")]
    [InlineData("ABCDEFGH", "ABCDEFGH")]
    [InlineData("51288299", "51288299")]
    [InlineData("ABCDEFG", "ABCDEFG")]
    [InlineData("3011234", "3011234")]
    [InlineData("12345", "12345")]
    public void LicensePlateNormalizer_FormatDisplay_CoversAllBranches(string? input, string expected)
    {
        LicensePlateNormalizer.FormatDisplay(input).Should().Be(expected);
    }

    [Fact]
    public void SessionFeeCalculator_ShouldRespectGraceAndFirstBlockTariff()
    {
        var pricing = SessionPricingSnapshot.Default;
        var entry = new DateTime(2026, 10, 23, 8, 0, 0, DateTimeKind.Utc);

        var withinGrace = SessionFeeCalculator.Calculate(entry, entry.AddMinutes(10), pricing);
        withinGrace.FeeVnd.Should().Be(0);

        var firstBlock = SessionFeeCalculator.Calculate(entry, entry.AddMinutes(80), pricing);
        firstBlock.FeeVnd.Should().Be(30_000);

        var twoHours = SessionFeeCalculator.Calculate(entry, entry.AddMinutes(130), pricing);
        twoHours.FeeVnd.Should().Be(40_000);
    }

    [Fact]
    public void ParkingSession_CreateCheckIn_WhenReservationIdProvided_ShouldPreserveBookingLink()
    {
        var reservationId = Guid.NewGuid();

        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "A-12",
            "51A-12345",
            string.Empty,
            null,
            98,
            true,
            SessionPricingSnapshot.Default,
            reservationId: reservationId);

        session.ReservationId.Should().Be(reservationId);
    }
}
