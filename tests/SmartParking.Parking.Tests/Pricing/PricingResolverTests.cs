using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartParking.Parking.Application.Features.Pricing;
using SmartParking.Parking.Application.Features.Pricing.Common;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Tests.Pricing;

public class PricingResolverTests
{
    private static readonly Guid Lot = Guid.NewGuid();
    private static readonly DateTime T0 = new(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);

    private static LotPricingPolicy V(int version, DateTime effectiveFrom) =>
        LotPricingPolicy.Create(Lot, version, effectiveFrom, null, PricingTerms.Default with { HourlyPrice = version * 1000 });

    [Fact]
    public void EffectiveAt_PicksLatestStartedVersion_IgnoresFutureOnes()
    {
        var versions = new[] { V(1, T0), V(2, T0.AddDays(10)), V(3, T0.AddDays(20)) };

        PricingResolver.EffectiveAt(versions, T0.AddDays(-1)).Should().BeNull();
        PricingResolver.EffectiveAt(versions, T0).Should().BeSameAs(versions[0]);
        PricingResolver.EffectiveAt(versions, T0.AddDays(15)).Should().BeSameAs(versions[1]);
        PricingResolver.EffectiveAt(versions, T0.AddDays(10)).Should().BeSameAs(versions[1], "EffectiveFrom is inclusive");
        PricingResolver.EffectiveAt(versions, T0.AddDays(30)).Should().BeSameAs(versions[2]);
    }

    [Fact]
    public void EffectiveAt_SameStart_HighestVersionWins_OrderIrrelevant()
    {
        var versions = new[] { V(3, T0.AddDays(1)), V(1, T0), V(2, T0.AddDays(1)) };

        PricingResolver.EffectiveAt(versions, T0.AddDays(2))!.Version.Should().Be(3);
    }

    [Fact]
    public void EffectiveAt_ScheduledEarlierThanAnExistingFutureVersion()
    {
        // v2 scheduled for day 20, then v3 created for day 10: v3 applies from day 10 until v2 starts
        var versions = new[] { V(1, T0), V(2, T0.AddDays(20)), V(3, T0.AddDays(10)) };

        PricingResolver.EffectiveAt(versions, T0.AddDays(12))!.Version.Should().Be(3);
        PricingResolver.EffectiveAt(versions, T0.AddDays(25))!.Version.Should().Be(2);
    }

    [Fact]
    public void DefaultTerms_FollowSrs351()
    {
        var d = PricingTerms.Default;
        (d.GraceMinutes, d.RoundingMinutes, d.FirstBlockMinutes, d.FirstBlockPrice, d.HourlyPrice).Should().Be((15, 15, 90, 30_000L, 10_000L));
        (d.ExtendedBlockMinutes, d.ExtendedBlockPrice, d.OvernightFee, d.MonthlyFee, d.MaxDynamicMultiplier).Should().Be((720, 75_000L, 50_000L, 1_600_000L, 1.5m));
        (d.OvernightStart, d.OvernightEnd).Should().Be((new TimeOnly(22, 0), new TimeOnly(6, 0)));
    }

    [Theory]
    [InlineData("22:00", "06:00", true)]
    [InlineData("00:00", "05:00", true)]
    [InlineData("22:00", "22:00", false)]
    public void Validator_OvernightWindow(string start, string end, bool valid)
    {
        var command = new UpdatePricingCommand(Guid.NewGuid(), Guid.NewGuid(), null, 15, 15, 90, 30_000, 10_000, 720, 75_000, 50_000, start, end, 1_600_000, 1.5m);
        new UpdatePricingCommandValidator().Validate(command).IsValid.Should().Be(valid);
    }
}

/// <summary>The pricing migration gives every existing lot the default tariff (own LocalDB database).</summary>
[Collection(SmartParking.Parking.Tests.Infrastructure.IsolatedDatabaseCollection.Name)]
public class PricingMigrationTests : IAsyncLifetime
{
    private const string DatabaseName = "SmartParking_Parking_Tests_PricingMigration";

    private static ParkingDbContext NewContext() => new(new DbContextOptionsBuilder<ParkingDbContext>()
        .UseSqlServer(
            $@"Server=(localdb)\MSSQLLocalDB;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=true;",
            b => b.MigrationsAssembly(typeof(ParkingDbContext).Assembly.FullName))
        .Options);

    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        db.Database.GetDbConnection().Database.Should().Be(DatabaseName);
        await db.Database.EnsureDeletedAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }

    /// <summary>
    /// A lot created before tariffs existed gets the default tariff as version 1 after every migration, including the
    /// schedule filled in by FillLegacyPeakWindows.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ExistingLots_GetDefaultTariff_Version1()
    {
        await using var db = NewContext();
        var migrator = db.GetService<IMigrator>();
        var all = db.Database.GetMigrations().ToList();
        var beforePricing = all[all.FindIndex(m => m.EndsWith("_AddLotPricingPolicy")) - 1];

        await migrator.MigrateAsync(beforePricing);
        var lotId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($@"
INSERT INTO ParkingLots (Id, Code, Name, Address, TotalFloors, TotalCapacity, Width, Depth, FloorHeight, CreatedAt,
    Latitude, Longitude, Status, IsActive, Is24Hours, IsCovered, Amenities, SearchRadiusMeters, SupportedVehicleTypes)
VALUES ({lotId}, 'bai-cu', N'Bãi cũ', N'1 Đường A', 0, 0, 86, 42, 3.8, SYSUTCDATETIME(),
    10.5, 106.5, 0, 1, 1, 0, 0, 1000, 1)");

        await migrator.MigrateAsync();

        var policy = await db.LotPricingPolicies.SingleAsync(p => p.ParkingLotId == lotId);
        policy.Version.Should().Be(1);
        policy.CreatedBy.Should().BeNull();
        // Compared by content: the schedule list filled in by FillLegacyPeakWindows is a different instance
        policy.Terms.Should().BeEquivalentTo(PricingTerms.Default);
        policy.Terms.PeakWindows.Should().Equal(PricingTerms.Default.PeakWindows);
    }
}
