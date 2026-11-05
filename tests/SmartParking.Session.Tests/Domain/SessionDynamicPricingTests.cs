using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Session.Persistence.Context;
using Xunit;

namespace SmartParking.Session.Tests.Domain;

/// <summary>
/// US-6.2: the dynamic multiplier locked at check-in scales the time-based fee (rounded up to 1 000 VND) and never the
/// overnight fee.
/// </summary>
public class SessionDynamicPricingTests
{
    private static readonly SessionPricingSnapshot Surge = SessionPricingSnapshot.Default with { DynamicMultiplier = 1.5m };

    /// <summary>Vietnam wall-clock time in November 2026 as UTC.</summary>
    private static DateTime Vn(int day, int hour, int minute = 0) =>
        new DateTime(2026, 11, day, hour, minute, 0, DateTimeKind.Utc).AddHours(-7);

    private static long Fee(DateTime entry, DateTime exit, SessionPricingSnapshot pricing) =>
        SessionFeeCalculator.Calculate(entry, exit, pricing).FeeVnd;

    [Theory]
    [InlineData(120, 40_000, 60_000)]   // 30 000 + 10 000
    [InlineData(180, 50_000, 75_000)]   // 30 000 + 20 000
    [InlineData(90, 30_000, 45_000)]
    public void Multiplier_ScalesTheTimeBasedFee(int minutes, long normal, long surge)
    {
        var entry = Vn(4, 10);

        Fee(entry, entry.AddMinutes(minutes), SessionPricingSnapshot.Default).Should().Be(normal);
        Fee(entry, entry.AddMinutes(minutes), Surge).Should().Be(surge);
    }

    [Fact]
    public void ScaledFee_IsRoundedUpTo1000Vnd()
    {
        // 30 000 + 10 000 = 40 000 x 1.15 = 46 000; 50 000 x 1.15 = 57 500 -> 58 000
        var pricing = SessionPricingSnapshot.Default with { DynamicMultiplier = 1.15m };
        var entry = Vn(4, 10);

        Fee(entry, entry.AddMinutes(120), pricing).Should().Be(46_000);
        Fee(entry, entry.AddMinutes(180), pricing).Should().Be(58_000);
    }

    [Fact]
    public void OvernightFee_IsNotScaled()
    {
        // 22:00 -> 03:00: 70 000 by time x 1.5 = 105 000, plus 50 000 overnight
        Fee(Vn(4, 22), Vn(5, 3), Surge).Should().Be(155_000);
        Fee(Vn(4, 22), Vn(5, 3), SessionPricingSnapshot.Default).Should().Be(120_000);
    }

    [Fact]
    public void GracePeriod_StaysFree()
    {
        Fee(Vn(4, 17), Vn(4, 17, 15), Surge).Should().Be(0);
    }

    [Fact]
    public void FreeTariff_StaysFree()
    {
        var free = Surge with { FirstBlockPriceVnd = 0, HourlyPriceVnd = 0, OvernightFeeVnd = 0 };

        Fee(Vn(4, 10), Vn(4, 15), free).Should().Be(0);
    }

    [Fact]
    public void BeyondOneDay_ScalesTheExtendedBlocksToo()
    {
        // 24 h 01 m from 08:00: (260 000 + 75 000) x 1.5 = 502 500 -> 503 000, plus one night 50 000
        Fee(Vn(4, 8), Vn(5, 8, 1), Surge).Should().Be(553_000);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.5)]
    [InlineData(0.0)]
    [InlineData(-3.0)]
    public void ApplyDynamicMultiplier_AtOrBelow1_LeavesTheFeeUnchanged(double multiplier)
    {
        SessionFeeCalculator.ApplyDynamicMultiplier(41_234, (decimal)multiplier).Should().Be(41_234);
    }

    [Theory]
    [InlineData(0.0, 1.0)]       // older Parking does not send the field
    [InlineData(double.NaN, 1.0)]
    [InlineData(0.8, 1.0)]
    [InlineData(1.2, 1.2)]
    [InlineData(1.5, 1.5)]
    [InlineData(3.0, 1.5)]       // capped at the BR-PAY-05 maximum
    public void Mapper_KeepsTheMultiplierWithin1To1_5(double sent, double expected)
    {
        var snapshot = SessionPricingSnapshotMapper.FromTariff(15, 15, 90, 30_000, 10_000, 50_000, 720, 75_000, "22:00", "06:00", sent);

        snapshot.DynamicMultiplier.Should().Be((decimal)expected);
    }

    [Fact]
    public void Session_LocksTheMultiplierAtCheckIn()
    {
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A01", "51H-123.45", "entry.jpg", null, 95, true, Surge,
            entryTimeUtc: Vn(4, 17, 30));

        session.DynamicMultiplier.Should().Be(1.5m);
        session.GetPricingSnapshot().DynamicMultiplier.Should().Be(1.5m);
        session.EstimateFeeAt(Vn(4, 20, 30)).FeeVnd.Should().Be(75_000);
    }

    [Fact]
    public void DynamicMultiplier_DefaultsTo1_ForSessionsSavedBeforeDynamicPricing()
    {
        var options = new DbContextOptionsBuilder<SessionDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options;
        using var context = new SessionDbContext(options);

        var property = context.Model.FindEntityType(typeof(ParkingSession))!
            .FindProperty(nameof(ParkingSession.DynamicMultiplier))!;

        property.GetDefaultValue().Should().Be(1.0m);
        (property.GetPrecision(), property.GetScale()).Should().Be((3, 2));
    }
}
