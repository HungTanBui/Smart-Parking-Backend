using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Persistence.Context;

namespace SmartParking.Notification.Tests.Persistence;

/// <summary>Checks the query indexes and delete rules added for the Notification database.</summary>
public class DatabaseIndexTests
{
    private static readonly DbContextOptions<NotificationDbContext> Options =
        new DbContextOptionsBuilder<NotificationDbContext>()
            .UseSqlServer("Server=.;Database=x;Trusted_Connection=True").Options;

    /// <summary>Verifies that the index exists with the expected columns and filter and is not unique.</summary>
    /// <param name="entity">The indexed entity.</param>
    /// <param name="columns">The indexed properties in order, separated by commas.</param>
    /// <param name="filter">The expected index filter, or null for a full index.</param>
    [Theory]
    [InlineData(typeof(UserNotification), "UserId,CreatedAt,Id", null)]
    [InlineData(typeof(UserNotification), "CreatedAt", null)]
    [InlineData(typeof(UserNotification), "CreatedAt", "[EmailStatus] = 'Pending'")]
    [InlineData(typeof(UserNotification), "CreatedAt", "[PushStatus] = 'Pending'")]
    public void Model_HasNonUniqueIndex(Type entity, string columns, string? filter)
    {
        using var context = new NotificationDbContext(Options);
        var expected = columns.Split(',');

        var index = context.Model.FindEntityType(entity)!.GetIndexes().Should()
            .ContainSingle(i => i.Properties.Select(p => p.Name).SequenceEqual(expected) && i.GetFilter() == filter).Which;

        index.IsUnique.Should().BeFalse();
    }

    /// <summary>Verifies that the Notification migrations include the one that adds these indexes.</summary>
    [Fact]
    public void GetMigrations_IncludesDatabaseIndexesAndDeleteRules()
    {
        using var context = new NotificationDbContext(Options);
        context.Database.GetMigrations().Should().Contain(id => id.EndsWith("_DatabaseIndexesAndDeleteRules"));
    }
}
