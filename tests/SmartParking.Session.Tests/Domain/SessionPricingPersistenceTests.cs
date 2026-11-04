using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Persistence.Context;
using Xunit;

namespace SmartParking.Session.Tests.Domain;

/// <summary>
/// Guards how the pricing snapshot is saved: a free (0 VND) price must reach the database as 0.
/// </summary>
public class SessionPricingPersistenceTests
{
    [Fact]
    public void ExtendedBlockPrice_ZeroIsSavedAsZero_NotReplacedByTheDatabaseDefault()
    {
        // Building the model needs no database connection.
        var options = new DbContextOptionsBuilder<SessionDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options;
        using var context = new SessionDbContext(options);

        var property = context.Model.FindEntityType(typeof(ParkingSession))!
            .FindProperty(nameof(ParkingSession.ExtendedBlockPriceVnd))!;

        // EF skips a column on insert when the value equals the sentinel and lets the database default (75 000) win,
        // so the sentinel must not be 0.
        property.GetDefaultValue().Should().Be(75_000L);
        property.Sentinel.Should().Be(-1L);
    }
}
