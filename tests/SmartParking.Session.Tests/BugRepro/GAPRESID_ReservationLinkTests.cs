// Feature gap GAP-RESID: a parking session must remember which reservation it came from.
// Expected: ParkingSession has a nullable Guid ReservationId, and the EF model has a unique filtered index on ParkingSessions.ReservationId
// (PE condition), so one reservation can never open two sessions.
// Owner must change: ParkingSession.cs (new property), ParkingSessionConfiguration.cs (index) + migration, ConfirmCheckInCommandHandler.cs:~120 (set it when the plate matches). Owner: nguyenhongduy1122-ui / Bui Tan Hung.
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Persistence.Context;

namespace SmartParking.Session.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "GAP-RESID")]
public class GAPRESID_ReservationLinkTests
{
    [Fact]
    public void ParkingSession_ShouldHaveNullableGuidReservationId()
    {
        // Arrange / Act
        var property = typeof(ParkingSession).GetProperty("ReservationId");

        // Assert
        property.Should().NotBeNull("GAP-RESID: ParkingSession has no ReservationId, so check-out can only guess the booking by plate and time");
        property!.PropertyType.Should().Be(typeof(Guid?));
    }

    [Fact]
    public void SessionModel_ShouldHaveUniqueFilteredIndexOnReservationId()
    {
        // Arrange
        using var db = new SessionDbContext(new DbContextOptionsBuilder<SessionDbContext>()
            .UseSqlServer("Server=.;Database=BugRepro;Trusted_Connection=True;TrustServerCertificate=true;").Options);

        // Act
        var entity = db.Model.FindEntityType(typeof(ParkingSession))!;
        var match = entity.GetIndexes().Where(i => i.IsUnique && i.GetFilter() != null
            && i.Properties.Any(p => p.Name == "ReservationId")).ToList();

        // Assert
        match.Should().NotBeEmpty("GAP-RESID: no unique filtered index on ParkingSessions.ReservationId");
    }
}
