using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Tests.Pricing;

/// <summary>
/// Runs migration FillLegacyPeakWindows on a real LocalDB database: legacy rows get exactly the schedule their legacy
/// columns stand for (read back through the EF converter), and a row that would change price stops the migration
/// without changing anything.
/// </summary>
[Collection(SmartParking.Parking.Tests.Infrastructure.IsolatedDatabaseCollection.Name)]
public class FillLegacyPeakWindowsMigrationTests : IAsyncLifetime
{
    private const string DatabaseName = "SmartParking_Parking_Tests_FillPeak";

    /// <summary>Context on the dedicated migration-test database.</summary>
    /// <returns>A new context.</returns>
    private static ParkingDbContext NewContext() => new(new DbContextOptionsBuilder<ParkingDbContext>()
        .UseSqlServer(
            $@"Server=(localdb)\MSSQLLocalDB;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=true;",
            sql => sql.MigrationsAssembly(typeof(ParkingDbContext).Assembly.FullName))
        .Options);

    /// <summary>Starts from an empty database.</summary>
    /// <returns>The completed task.</returns>
    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }

    /// <summary>Drops the database.</summary>
    /// <returns>The completed task.</returns>
    public async Task DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }

    /// <summary>Migrates up to the migration just before FillLegacyPeakWindows and adds one lot.</summary>
    /// <param name="db">Context.</param>
    /// <returns>The lot id.</returns>
    private static async Task<Guid> PrepareLegacyDatabaseAsync(ParkingDbContext db)
    {
        var all = db.Database.GetMigrations().ToList();
        var before = all[all.FindIndex(m => m.EndsWith("_FillLegacyPeakWindows", StringComparison.Ordinal)) - 1];
        await db.GetService<IMigrator>().MigrateAsync(before);

        var lot = ParkingLot.Create("LOT-PEAK", "Bãi cũ", "1 Đường A", 20);
        db.ParkingLots.Add(lot);
        await db.SaveChangesAsync();
        return lot.Id;
    }

    /// <summary>Inserts a tariff version with only the legacy peak columns (schedule NULL), as saved before 16/11.</summary>
    /// <param name="db">Context.</param>
    /// <param name="lotId">Lot.</param>
    /// <param name="version">Version number.</param>
    /// <param name="start">First window start.</param>
    /// <param name="end">First window end.</param>
    /// <param name="secondStart">Second window start, or null.</param>
    /// <param name="secondEnd">Second window end, or null.</param>
    /// <param name="weekdaysOnly">Weekdays flag.</param>
    /// <returns>The completed task.</returns>
    private static Task InsertLegacyAsync(
        ParkingDbContext db, Guid lotId, int version, string start, string end, string? secondStart, string? secondEnd, bool weekdaysOnly) =>
        db.Database.ExecuteSqlInterpolatedAsync($@"
INSERT INTO LotPricingPolicies (Id, ParkingLotId, Version, EffectiveFrom, CreatedAt, GraceMinutes, RoundingMinutes,
    FirstBlockMinutes, FirstBlockPrice, HourlyPrice, ExtendedBlockMinutes, ExtendedBlockPrice, OvernightFee, OvernightStart,
    OvernightEnd, MonthlyFee, MaxDynamicMultiplier, PeakStart, PeakEnd, SecondPeakStart, SecondPeakEnd, PeakWeekdaysOnly,
    PeakMultiplier, PeakWindowsJson)
VALUES ({Guid.NewGuid()}, {lotId}, {version}, SYSUTCDATETIME(), SYSUTCDATETIME(), 15, 15, 90, 30000, 10000, 720, 75000, 50000,
    '22:00', '06:00', 1600000, 1.5, {start}, {end}, {secondStart}, {secondEnd}, {weekdaysOnly}, 1.2, NULL)");

    /// <summary>
    /// Every convertible legacy shape gets exactly <see cref="SmartParking.Parking.Domain.ValueObjects.PricingTerms.LegacyWindows"/>,
    /// read back through the EF JSON converter; the column becomes NOT NULL.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task LegacyRows_GetTheScheduleTheirColumnsStandFor()
    {
        await using (var db = NewContext())
        {
            var lotId = await PrepareLegacyDatabaseAsync(db);
            await InsertLegacyAsync(db, lotId, 2, "07:00", "09:00", "17:00", "19:00", true);
            await InsertLegacyAsync(db, lotId, 3, "07:00", "09:00", "17:00", "19:00", false);
            await InsertLegacyAsync(db, lotId, 4, "06:30", "08:45", null, null, true);
            await InsertLegacyAsync(db, lotId, 5, "00:00", "00:00", null, null, true);
            await InsertLegacyAsync(db, lotId, 6, "22:00", "02:00", null, null, false);
            await InsertLegacyAsync(db, lotId, 7, "00:00", "06:00", "18:00", "00:00", true);
            await InsertLegacyAsync(db, lotId, 8, "07:00", "09:00", "17:00", null, true);

            await db.Database.MigrateAsync();
        }

        await using (var db = NewContext())
        {
            var policies = await db.LotPricingPolicies.AsNoTracking().ToListAsync();
            policies.Should().HaveCount(7);
            foreach (var p in policies)
            {
                p.PeakWindows.Should().Equal(p.Terms.LegacyWindows(), "version {0}", p.Version);
            }

            var nullable = await db.Database.SqlQueryRaw<bool>(
                "SELECT CAST(is_nullable AS bit) AS Value FROM sys.columns WHERE object_id = OBJECT_ID('LotPricingPolicies') AND name = 'PeakWindowsJson'")
                .SingleAsync();
            nullable.Should().BeFalse();
        }
    }

    /// <summary>
    /// A weekdays-only legacy window past midnight stops the migration: the error names it, the migration is not
    /// recorded, and no row is changed (the convertible row next to it stays NULL too).
    /// </summary>
    /// <param name="start">First window start.</param>
    /// <param name="end">First window end.</param>
    /// <param name="secondStart">Second window start, or null.</param>
    /// <param name="secondEnd">Second window end, or null.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData("22:00", "02:00", null, null)]         // first window past midnight
    [InlineData("07:00", "09:00", "23:00", "01:00")]   // second window past midnight
    public async Task WeekdaysOnlyWindowPastMidnight_StopsTheMigration_AndChangesNothing(
        string start, string end, string? secondStart, string? secondEnd)
    {
        await using var db = NewContext();
        var lotId = await PrepareLegacyDatabaseAsync(db);
        await InsertLegacyAsync(db, lotId, 2, "07:00", "09:00", "17:00", "19:00", true);
        await InsertLegacyAsync(db, lotId, 3, start, end, secondStart, secondEnd, true);

        var migrate = async () => await db.Database.MigrateAsync();

        (await migrate.Should().ThrowAsync<SqlException>()).Which.Message.Should().Contain("FillLegacyPeakWindows");
        (await db.Database.GetAppliedMigrationsAsync()).Should().NotContain(m => m.EndsWith("_FillLegacyPeakWindows", StringComparison.Ordinal));
        var stillNull = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS Value FROM LotPricingPolicies WHERE PeakWindowsJson IS NULL").SingleAsync();
        stillNull.Should().Be(2); // both inserted rows, the convertible one included: the whole migration rolled back
    }
}
