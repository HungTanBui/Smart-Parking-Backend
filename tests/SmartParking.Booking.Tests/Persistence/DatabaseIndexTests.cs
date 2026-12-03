using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Persistence.Context;

namespace SmartParking.Booking.Tests.Persistence;

/// <summary>Checks the query indexes and delete rules added for the Booking database.</summary>
public class DatabaseIndexTests
{
    private static readonly DbContextOptions<BookingDbContext> Options =
        new DbContextOptionsBuilder<BookingDbContext>()
            .UseSqlServer("Server=.;Database=x;Trusted_Connection=True").Options;

    /// <summary>Verifies that the index exists with the expected columns and filter and is not unique.</summary>
    /// <param name="entity">The indexed entity.</param>
    /// <param name="columns">The indexed properties in order, separated by commas.</param>
    /// <param name="filter">The expected index filter, or null for a full index.</param>
    [Theory]
    [InlineData(typeof(MonthlySubscription), "Status,EndDate,Id", null)]
    [InlineData(typeof(Reservation), "Status,StartTime,Id", null)]
    public void Model_HasNonUniqueIndex(Type entity, string columns, string? filter)
    {
        using var context = new BookingDbContext(Options);
        var expected = columns.Split(',');

        var index = context.Model.FindEntityType(entity)!.GetIndexes().Should()
            .ContainSingle(i => i.Properties.Select(p => p.Name).SequenceEqual(expected) && i.GetFilter() == filter).Which;

        index.IsUnique.Should().BeFalse();
    }

    /// <summary>Verifies that ledger rows cannot be removed by deleting their parent row.</summary>
    /// <param name="dependent">The entity that holds the foreign key.</param>
    /// <param name="propertyName">The foreign key property.</param>
    /// <param name="principal">The parent entity.</param>
    [Theory]
    [InlineData(typeof(SubscriptionOrder), nameof(SubscriptionOrder.MonthlySubscriptionId), typeof(MonthlySubscription))]
    public void Model_ForeignKeyRestrictsDelete(Type dependent, string propertyName, Type principal)
    {
        using var context = new BookingDbContext(Options);
        var foreignKey = context.Model.FindEntityType(dependent)!.GetForeignKeys().Should()
            .ContainSingle(key => key.Properties.Count == 1 && key.Properties[0].Name == propertyName).Which;

        foreignKey.PrincipalEntityType.ClrType.Should().Be(principal);
        foreignKey.DeleteBehavior.Should().Be(DeleteBehavior.Restrict);
    }

    /// <summary>Verifies that the Booking migrations include the one that adds these indexes.</summary>
    [Fact]
    public void GetMigrations_IncludesDatabaseIndexesAndDeleteRules()
    {
        using var context = new BookingDbContext(Options);
        context.Database.GetMigrations().Should().Contain(id => id.EndsWith("_DatabaseIndexesAndDeleteRules"));
    }
}
