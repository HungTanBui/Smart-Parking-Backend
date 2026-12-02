using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Tests;

public class SameDatabaseForeignKeyTests
{
    private static readonly DbContextOptions<WorkforceDbContext> Options =
        new DbContextOptionsBuilder<WorkforceDbContext>()
            .UseSqlServer("Server=.;Database=x;Trusted_Connection=True").Options;

    /// <summary>Verifies the principal, delete behavior, and nullability of each vacancy and payroll reference.</summary>
    /// <param name="dependent">The entity that holds the foreign key.</param>
    /// <param name="propertyName">The foreign key property.</param>
    /// <param name="principal">The referenced entity.</param>
    /// <param name="required">Whether the reference is required.</param>
    [Theory]
    [InlineData(typeof(ShiftVacancy), nameof(ShiftVacancy.ShiftId), typeof(Shift), true)]
    [InlineData(typeof(ShiftVacancy), nameof(ShiftVacancy.PositionId), typeof(LotPosition), true)]
    [InlineData(typeof(ShiftVacancy), nameof(ShiftVacancy.LeaveRequestId), typeof(LeaveRequest), false)]
    [InlineData(typeof(PayrollPeriod), nameof(PayrollPeriod.RuleSetId), typeof(PayrollRuleSet), true)]
    public void Model_HasRestrictedForeignKey(Type dependent, string propertyName, Type principal, bool required)
    {
        using var context = new WorkforceDbContext(Options);
        var foreignKey = context.Model.FindEntityType(dependent)!.GetForeignKeys().Should()
            .ContainSingle(key => key.Properties.Count == 1 && key.Properties[0].Name == propertyName).Which;

        foreignKey.PrincipalEntityType.ClrType.Should().Be(principal);
        foreignKey.PrincipalKey.Properties.Select(property => property.Name).Should().Equal("Id");
        foreignKey.DeleteBehavior.Should().Be(DeleteBehavior.Restrict);
        foreignKey.IsRequired.Should().Be(required);
    }

    /// <summary>Verifies that the Workforce migrations include the one that adds the same-database foreign keys.</summary>
    [Fact]
    public void GetMigrations_IncludesAddSameDatabaseForeignKeys()
    {
        using var context = new WorkforceDbContext(Options);
        context.Database.GetMigrations().Should().Contain(id => id.EndsWith("_AddSameDatabaseForeignKeys"));
    }
}
