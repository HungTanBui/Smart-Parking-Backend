using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Persistence;

/// <summary>
/// Applies migrations at startup. The Parking database used to be created with EnsureCreated (no
/// __EFMigrationsHistory table), which MigrateAsync cannot upgrade: such a database is dropped and recreated
/// in Development, and startup stops with a clear message in any other environment.
/// </summary>
public static class ParkingDatabaseInitializer
{
    public static async Task MigrateAsync(
        ParkingDbContext context,
        bool isDevelopment,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var databaseName = context.Database.GetDbConnection().Database;
        var creator = context.GetService<IRelationalDatabaseCreator>();

        if (await creator.ExistsAsync(cancellationToken) &&
            !await context.GetService<IHistoryRepository>().ExistsAsync(cancellationToken))
        {
            if (!isDevelopment)
            {
                throw new InvalidOperationException(
                    $"Database '{databaseName}' exists but has no __EFMigrationsHistory table (it was created with EnsureCreated). " +
                    $"Drop it once (DROP DATABASE [{databaseName}]) and restart the Parking service to recreate it with migrations.");
            }

            logger.LogWarning(
                "Database '{Database}' was created with EnsureCreated (no __EFMigrationsHistory table). " +
                "Development environment: dropping and recreating it with migrations. The sample lot is seeded again; any other data in this database is lost.",
                databaseName);

            await context.Database.EnsureDeletedAsync(cancellationToken);
        }

        await context.Database.MigrateAsync(cancellationToken);
    }
}
