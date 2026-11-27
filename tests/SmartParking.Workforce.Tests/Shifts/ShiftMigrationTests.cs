using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Tests.Infrastructure;

namespace SmartParking.Workforce.Tests.Shifts;

[Collection(WorkforceApiCollection.Name)]
public class ShiftMigrationTests
{
    private readonly WorkforceApiFactory _factory;

    /// <summary>Initializes the migration test with the shared migrated factory.</summary>
    /// <param name="factory">The Parking API test factory.</param>
    public ShiftMigrationTests(WorkforceApiFactory factory)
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
            await db.FaceEnrollments.CountAsync(),
            await db.ShiftVacancies.CountAsync(),
            await db.ShiftReplacementLogs.CountAsync()
        });

        // Other tests of the collection share this database, so the tables may already hold rows:
        // the point is that every new table exists and can be queried.
        counts.Should().HaveCount(9).And.OnlyContain(count => count >= 0);

        // Cover ShiftVacancyRepository.GetByIdAsync
        var missingVacancy = await _factory.WithDbAsync(db =>
            new SmartParking.Workforce.Persistence.Repositories.ShiftVacancyRepository(db).GetByIdAsync(Guid.NewGuid()));
        missingVacancy.Should().BeNull();
    }
}
