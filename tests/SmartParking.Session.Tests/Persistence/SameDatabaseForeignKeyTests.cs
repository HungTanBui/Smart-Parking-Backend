using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Persistence.Context;

namespace SmartParking.Session.Tests.Persistence;

public class SameDatabaseForeignKeyTests
{
    private static readonly DbContextOptions<SessionDbContext> Options =
        new DbContextOptionsBuilder<SessionDbContext>()
            .UseSqlServer("Server=.;Database=x;Trusted_Connection=True").Options;

    /// <summary>Verifies the principal, delete behavior, and nullability of each session reference.</summary>
    /// <param name="dependent">The entity that holds the foreign key.</param>
    /// <param name="propertyName">The foreign key property.</param>
    [Theory]
    [InlineData(typeof(LostTicketDocument), nameof(LostTicketDocument.SessionId))]
    [InlineData(typeof(CheckoutSyncTask), nameof(CheckoutSyncTask.SessionId))]
    public void Model_HasRestrictedForeignKey(Type dependent, string propertyName)
    {
        using var context = new SessionDbContext(Options);
        var foreignKey = context.Model.FindEntityType(dependent)!.GetForeignKeys().Should()
            .ContainSingle(key => key.Properties.Count == 1 && key.Properties[0].Name == propertyName).Which;

        foreignKey.PrincipalEntityType.ClrType.Should().Be(typeof(ParkingSession));
        foreignKey.PrincipalKey.Properties.Select(property => property.Name).Should().Equal("Id");
        foreignKey.DeleteBehavior.Should().Be(DeleteBehavior.Restrict);
        foreignKey.IsRequired.Should().BeTrue();
    }

    /// <summary>Verifies that the Session migrations include the one that adds the same-database foreign keys.</summary>
    [Fact]
    public void GetMigrations_IncludesAddSameDatabaseForeignKeys()
    {
        using var context = new SessionDbContext(Options);
        context.Database.GetMigrations().Should().Contain(id => id.EndsWith("_AddSameDatabaseForeignKeys"));
    }
}
