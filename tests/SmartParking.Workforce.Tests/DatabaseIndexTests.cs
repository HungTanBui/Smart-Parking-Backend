using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Tests;

/// <summary>Checks the query indexes and delete rules added for the Workforce database.</summary>
public class DatabaseIndexTests
{
    private static readonly DbContextOptions<WorkforceDbContext> Options =
        new DbContextOptionsBuilder<WorkforceDbContext>()
            .UseSqlServer("Server=.;Database=x;Trusted_Connection=True").Options;

    /// <summary>Verifies that the index exists with the expected columns and filter and is not unique.</summary>
    /// <param name="entity">The indexed entity.</param>
    /// <param name="columns">The indexed properties in order, separated by commas.</param>
    /// <param name="filter">The expected index filter, or null for a full index.</param>
    [Theory]
    [InlineData(typeof(AttendanceChangeLog), "ShiftAssignmentId,ChangedAt,Id", null)]
    [InlineData(typeof(OvertimeRequest), "StaffUserId,CreatedAt,Id", null)]
    [InlineData(typeof(OvertimeRequest), "ParkingLotId,CreatedAt,Id", null)]
    [InlineData(typeof(LeaveRequest), "StaffUserId,CreatedAt,Id", null)]
    [InlineData(typeof(LeaveRequest), "ParkingLotId,CreatedAt,Id", null)]
    [InlineData(typeof(ShiftSwapRequest), "RequesterId,CreatedAt,Id", null)]
    [InlineData(typeof(ShiftSwapRequest), "ColleagueId,CreatedAt,Id", null)]
    [InlineData(typeof(ShiftSwapRequest), "ParkingLotId,CreatedAt,Id", null)]
    public void Model_HasNonUniqueIndex(Type entity, string columns, string? filter)
    {
        using var context = new WorkforceDbContext(Options);
        var expected = columns.Split(',');

        var index = context.Model.FindEntityType(entity)!.GetIndexes().Should()
            .ContainSingle(i => i.Properties.Select(p => p.Name).SequenceEqual(expected) && i.GetFilter() == filter).Which;

        index.IsUnique.Should().BeFalse();
    }

    /// <summary>Verifies that the Workforce migrations include the one that adds these indexes.</summary>
    [Fact]
    public void GetMigrations_IncludesDatabaseIndexesAndDeleteRules()
    {
        using var context = new WorkforceDbContext(Options);
        context.Database.GetMigrations().Should().Contain(id => id.EndsWith("_DatabaseIndexesAndDeleteRules"));
    }
}
