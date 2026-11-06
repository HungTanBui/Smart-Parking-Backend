using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.Shifts;

[Collection(ParkingApiCollection.Name)]
public class ShiftMigrationTests
{
    private readonly ParkingApiFactory _factory;

    /// <summary>Initializes the migration test with the shared migrated factory.</summary>
    /// <param name="factory">The Parking API test factory.</param>
    public ShiftMigrationTests(ParkingApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AddShiftManagerMigration_NewDbSetsAreQueryable()
    {
        var counts = await _factory.WithDbAsync(async db => new[]
        {
            await db.Shifts.CountAsync(),
            await db.ShiftAssignments.CountAsync(),
            await db.Attendances.CountAsync(),
            await db.AttendanceCorrections.CountAsync(),
            await db.AttendanceChangeLogs.CountAsync(),
            await db.AttendancePeriodLocks.CountAsync(),
            await db.FaceEnrollments.CountAsync()
        });

        // Other tests of the collection share this database, so the tables may already hold rows:
        // the point is that every new table exists and can be queried.
        counts.Should().HaveCount(7).And.OnlyContain(count => count >= 0);
    }
}
