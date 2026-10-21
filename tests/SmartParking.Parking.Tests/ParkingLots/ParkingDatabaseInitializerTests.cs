using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Persistence;

namespace SmartParking.Parking.Tests.ParkingLots;

/// <summary>
/// Startup migration on a database created by the old EnsureCreated call (no __EFMigrationsHistory).
/// Uses its own LocalDB database so it never touches a real one.
/// </summary>
[Collection(SmartParking.Parking.Tests.Infrastructure.IsolatedDatabaseCollection.Name)]
public class ParkingDatabaseInitializerTests : IAsyncLifetime
{
    private const string DatabaseName = "SmartParking_Parking_Tests_Legacy";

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

    [Fact]
    public async Task LegacyDatabase_OutsideDevelopment_StopsWithClearError()
    {
        await using (var legacy = NewContext())
        {
            await legacy.Database.EnsureCreatedAsync();
        }

        await using var db = NewContext();
        var act = () => ParkingDatabaseInitializer.MigrateAsync(db, isDevelopment: false, NullLogger.Instance);

        (await act.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage($"*{DatabaseName}*__EFMigrationsHistory*");
        (await db.Database.GetAppliedMigrationsAsync()).Should().BeEmpty("nothing is changed when startup stops");
    }

    [Fact]
    public async Task LegacyDatabase_InDevelopment_IsRecreatedWithMigrations()
    {
        await using (var legacy = NewContext())
        {
            await legacy.Database.EnsureCreatedAsync();
        }

        await using var db = NewContext();
        await ParkingDatabaseInitializer.MigrateAsync(db, isDevelopment: true, NullLogger.Instance);

        (await db.Database.GetPendingMigrationsAsync()).Should().BeEmpty();
        (await db.Database.GetAppliedMigrationsAsync()).Should().Contain(m => m.EndsWith("_AddParkingLotManagement"));
    }

    [Fact]
    public async Task MigratedDatabase_IsKept_EvenOutsideDevelopment()
    {
        await using (var first = NewContext())
        {
            await ParkingDatabaseInitializer.MigrateAsync(first, isDevelopment: false, NullLogger.Instance);
            first.ParkingLots.Add(SmartParking.Parking.Domain.Entities.ParkingLot.Create("giu-lai", "Bãi giữ lại", "1 Đường A"));
            await first.SaveChangesAsync();
        }

        await using var db = NewContext();
        await ParkingDatabaseInitializer.MigrateAsync(db, isDevelopment: true, NullLogger.Instance);

        (await db.ParkingLots.AnyAsync(l => l.Code == "giu-lai")).Should().BeTrue();
    }
}
