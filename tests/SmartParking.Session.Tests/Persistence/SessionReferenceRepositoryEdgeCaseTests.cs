using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Persistence.Context;
using SmartParking.Session.Persistence.Repositories;

namespace SmartParking.Session.Tests.Persistence;

public class SessionReferenceRepositoryEdgeCaseTests : IAsyncLifetime
{
    private readonly string _connection = @"Server=(localdb)\MSSQLLocalDB;Database=SmartParking_Session_ReferenceTests_" + Guid.NewGuid().ToString("N") + ";Trusted_Connection=True;TrustServerCertificate=true;";

    /// <summary>Creates the test context.</summary>
    /// <returns>The context.</returns>
    private SessionDbContext Context() => new(new DbContextOptionsBuilder<SessionDbContext>().UseSqlServer(_connection).Options);

    /// <summary>Creates the isolated test schema.</summary>
    /// <returns>The setup task.</returns>
    public async Task InitializeAsync() { await using var db = Context(); await db.Database.EnsureCreatedAsync(); }

    /// <summary>Removes the isolated test schema.</summary>
    /// <returns>The cleanup task.</returns>
    public async Task DisposeAsync() { await using var db = Context(); await db.Database.EnsureDeletedAsync(); }

    /// <summary>Checks lot reference queries isolate lots and preserve vehicle and booking metadata.</summary>
    /// <returns>The repository assertion task.</returns>
    [Fact]
    public async Task ReferenceQueries_MultipleLots_ReturnOnlyRequestedLotMetadata()
    {
        await using var db = Context(); var repo = new ParkingSessionRepository(db); var lot = Guid.NewGuid(); var booking = Guid.NewGuid();
        var session = ParkingSession.CreateCheckIn(Guid.NewGuid(), lot, Guid.NewGuid(), "a1", "51A12345", "entry.jpg", null, 90, false, SessionPricingSnapshot.Default, vehicleType: "Car", bodyType: "suv", reservationId: booking);
        var other = ParkingSession.CreateCheckIn(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "a1", "51B12345", "entry.jpg", null, 95, true, SessionPricingSnapshot.Default);
        await repo.AddAsync(session); await repo.AddAsync(other); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        (await repo.GetSessionIdsByLotAsync(lot)).Should().Equal(session.Id);
        var metadata = (await repo.GetSessionReferenceMetadataByLotAsync(lot)).Should().ContainSingle().Subject;
        metadata.Id.Should().Be(session.Id); metadata.VehicleType.Should().Be("Car"); metadata.BodyType.Should().Be("suv");
        metadata.EntryAutoAccepted.Should().BeFalse(); metadata.HasReservation.Should().BeTrue();
        (await repo.GetSessionReferenceMetadataByLotAsync(Guid.NewGuid())).Should().BeEmpty();
        (await repo.HasActiveSessionOnSlotAsync(lot, session.SlotId.ToString())).Should().BeTrue();
        (await repo.HasActiveSessionOnSlotAsync(lot, " a1 ")).Should().BeTrue();
        (await repo.HasActiveSessionOnSlotAsync(Guid.NewGuid(), "A1")).Should().BeFalse();
        (await repo.ExistsByReservationIdAsync(booking)).Should().BeTrue();
    }
}
