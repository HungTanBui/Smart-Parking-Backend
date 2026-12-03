using System.Reflection;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Moq;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Persistence.Context;
using SmartParking.Session.Persistence.Repositories;

namespace SmartParking.Session.Tests.Persistence;

public class ActiveSlotConstraintTests
{
    /// <summary>The database index enforces active occupancy separately for each lot.</summary>
    [Fact]
    public void Model_HasFilteredUniqueLotAndSlotIndex()
    {
        using var context = new SessionDbContext(new DbContextOptionsBuilder<SessionDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly;Integrated Security=true;TrustServerCertificate=true").Options);
        var index = context.Model.FindEntityType(typeof(ParkingSession))!.GetIndexes()
            .Single(x => x.GetDatabaseName() == "IX_ParkingSessions_Active_Lot_Slot");

        index.IsUnique.Should().BeTrue();
        index.Properties.Select(x => x.Name).Should().Equal("ParkingLotId", "SlotCode");
        index.GetFilter().Should().Be("[Status] = 'Active' AND [SlotCode] <> ''");
    }

    /// <summary>SQL Server duplicate-key errors for this index map to the same occupancy conflict.</summary>
    /// <param name="number">SQL error number.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(2601)]
    [InlineData(2627)]
    public async Task SaveChanges_ActiveSlotUniqueViolation_ThrowsSlotConflict(int number)
    {
        var db = new Mock<SessionDbContext>(new DbContextOptionsBuilder<SessionDbContext>().Options);
        db.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("duplicate", SqlError(number, "IX_ParkingSessions_Active_Lot_Slot")));

        var act = () => new UnitOfWork(db.Object).SaveChangesAsync();

        await act.Should().ThrowAsync<SlotOccupiedException>();
    }

    /// <summary>Unrelated database failures must retain their original error.</summary>
    /// <param name="number">SQL error number.</param>
    /// <param name="indexName">Index reported by SQL Server.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(2601, "IX_ParkingSessions_Active_NormalizedEntryPlate")]
    [InlineData(1205, "IX_ParkingSessions_Active_Lot_Slot")]
    public async Task SaveChanges_OtherDatabaseFailure_IsNotSlotConflict(int number, string indexName)
    {
        var db = new Mock<SessionDbContext>(new DbContextOptionsBuilder<SessionDbContext>().Options);
        var error = new DbUpdateException("failure", SqlError(number, indexName));
        db.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(error);

        var act = () => new UnitOfWork(db.Object).SaveChangesAsync();

        (await act.Should().ThrowAsync<DbUpdateException>()).Which.Should().BeSameAs(error);
    }

    /// <summary>Constructs a provider error without requiring a live SQL Server.</summary>
    /// <param name="number">Provider error number.</param>
    /// <param name="message">Provider message.</param>
    /// <returns>The provider exception.</returns>
    private static SqlException SqlError(int number, string message)
    {
        var constructor = typeof(SqlError).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
            .OrderBy(x => x.GetParameters().Length).First();
        var arguments = constructor.GetParameters().Select((p, i) => i switch
        {
            0 => (object)number,
            4 => message,
            _ => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null
        }).ToArray();
        var error = constructor.Invoke(arguments);
        var errors = (SqlErrorCollection)Activator.CreateInstance(typeof(SqlErrorCollection), nonPublic: true)!;
        typeof(SqlErrorCollection).GetMethod("Add", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(errors, [error]);
        return (SqlException)typeof(SqlException).GetMethod("CreateException", BindingFlags.Static | BindingFlags.NonPublic,
            null, [typeof(SqlErrorCollection), typeof(string)], null)!.Invoke(null, [errors, "16.0"])!;
    }
}
