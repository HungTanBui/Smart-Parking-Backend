using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Persistence.Context;
using SmartParking.Session.Persistence.Repositories;

namespace SmartParking.Session.Tests.Persistence;

/// <summary>Verifies the lost-ticket history filter and the session photo lookup against a real database.</summary>
public sealed class LostTicketDocumentRepositoryTests : IAsyncLifetime
{
    private readonly string _connection = @"Server=(localdb)\MSSQLLocalDB;Database=SmartParking_Session_LostTicketTests_" + Guid.NewGuid().ToString("N") + ";Trusted_Connection=True;TrustServerCertificate=true;";
    private readonly Guid _lotId = Guid.NewGuid();

    /// <summary>Creates the isolated test schema.</summary>
    /// <returns>The setup task.</returns>
    public async Task InitializeAsync() { await using var db = Context(); await db.Database.EnsureCreatedAsync(); }

    /// <summary>Removes the isolated test schema.</summary>
    /// <returns>The cleanup task.</returns>
    public async Task DisposeAsync() { await using var db = Context(); await db.Database.EnsureDeletedAsync(); }

    /// <summary>Creates a context bound to the isolated test database.</summary>
    /// <returns>The context.</returns>
    private SessionDbContext Context() => new(new DbContextOptionsBuilder<SessionDbContext>().UseSqlServer(_connection).Options);

    /// <summary>Creates a walk-in session of the test lot.</summary>
    /// <param name="plate">Entry plate.</param>
    /// <param name="slot">Slot code.</param>
    /// <param name="lotId">Lot of the session; the test lot when omitted.</param>
    /// <returns>The session entity.</returns>
    private ParkingSession Session(string plate, string slot, Guid? lotId = null) =>
        ParkingSession.CreateCheckIn(Guid.NewGuid(), lotId ?? _lotId, Guid.NewGuid(), slot, plate,
            "entry.jpg", null, 95, true, SessionPricingSnapshot.Default);

    /// <summary>Creates a document row for a session.</summary>
    /// <param name="session">Owning session.</param>
    /// <param name="uploadedAtUtc">Upload time, which also orders the rows.</param>
    /// <param name="expiresAtUtc">Expiration time.</param>
    /// <param name="deleted">Whether retention has already removed the photo.</param>
    /// <returns>The document entity.</returns>
    private static LostTicketDocument Document(ParkingSession session, DateTime uploadedAtUtc, DateTime expiresAtUtc, bool deleted = false)
    {
        var document = LostTicketDocument.Create(Guid.NewGuid(), session.Id, $"private/{session.Id:N}/{uploadedAtUtc.Ticks}.bin",
            "image/jpeg", 2048, "00", "test-key", Guid.NewGuid(), uploadedAtUtc, expiresAtUtc);
        if (deleted) document.MarkDeleted(uploadedAtUtc.AddHours(1));
        return document;
    }

    /// <summary>The LostTicket status returns only sessions that have a document row, deleted photos included, and still honours lot and search.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Fact]
    public async Task History_WithLostTicketStatus_ReturnsOnlySessionsWithDocumentRows()
    {
        var now = DateTime.UtcNow;
        var reported = Session("51A11111", "A01");
        var deletedOnly = Session("51A22222", "A02");
        var plain = Session("51A33333", "A03");
        var otherLotReported = Session("51A44444", "A04", Guid.NewGuid());
        await using var db = Context();
        db.ParkingSessions.AddRange(reported, deletedOnly, plain, otherLotReported);
        db.LostTicketDocuments.AddRange(
            Document(reported, now.AddHours(-5), now.AddDays(10)),
            Document(deletedOnly, now.AddHours(-4), now.AddHours(-1), deleted: true),
            Document(otherLotReported, now.AddHours(-3), now.AddDays(10)));
        await db.SaveChangesAsync();
        var repo = new ParkingSessionRepository(db);

        var (allItems, allCount) = await repo.GetHistoryPagedAsync(null, "lostticket", _lotId, 1, 20);
        Assert.Equal(2, allCount);
        Assert.Equal(2, allItems.Count);
        Assert.Contains(allItems, x => x.Id == reported.Id);
        Assert.Contains(allItems, x => x.Id == deletedOnly.Id);

        var (upperItems, upperCount) = await repo.GetHistoryPagedAsync(null, "LostTicket", _lotId, 1, 20);
        Assert.Equal(2, upperCount);
        Assert.Equal(2, upperItems.Count);

        var (searchItems, searchCount) = await repo.GetHistoryPagedAsync("51A11111", "LostTicket", _lotId, 1, 20);
        Assert.Equal(1, searchCount);
        Assert.Equal(reported.Id, Assert.Single(searchItems).Id);

        var (noDocumentItems, noDocumentCount) = await repo.GetHistoryPagedAsync(null, "lost-ticket", Guid.NewGuid(), 1, 20);
        Assert.Equal(0, noDocumentCount);
        Assert.Empty(noDocumentItems);
    }

    /// <summary>Session ids with a lost-ticket row are reported once, deleted photos included, and no other id is.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Fact]
    public async Task GetSessionIdsWithLostTicketAsync_ReturnsSessionsHoldingAnyDocumentRow()
    {
        var now = DateTime.UtcNow;
        var twoPhotos = Session("51A11111", "A01");
        var deleted = Session("51A22222", "A02");
        var plain = Session("51A33333", "A03");
        await using var db = Context();
        db.ParkingSessions.AddRange(twoPhotos, deleted, plain);
        db.LostTicketDocuments.AddRange(
            Document(twoPhotos, now.AddHours(-6), now.AddDays(10)),
            Document(twoPhotos, now.AddHours(-5), now.AddDays(10)),
            Document(deleted, now.AddHours(-4), now.AddHours(-1), deleted: true));
        await db.SaveChangesAsync();
        var repo = new ParkingSessionRepository(db);

        var withDocuments = await repo.GetSessionIdsWithLostTicketAsync([twoPhotos.Id, deleted.Id, plain.Id, Guid.NewGuid()]);
        Assert.Equal(2, withDocuments.Count);
        Assert.Contains(twoPhotos.Id, withDocuments);
        Assert.Contains(deleted.Id, withDocuments);
        Assert.DoesNotContain(plain.Id, withDocuments);

        Assert.Empty(await repo.GetSessionIdsWithLostTicketAsync([]));
    }

    /// <summary>The photo lookup returns every row of the session in upload order, including deleted and expired ones.</summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Fact]
    public async Task GetBySessionAsync_ReturnsEveryRowOfTheSessionInUploadOrder()
    {
        var now = DateTime.UtcNow;
        var session = Session("51A11111", "A01");
        var other = Session("51A22222", "A02");
        var newest = Document(session, now.AddMinutes(-5), now.AddDays(10));
        var oldest = Document(session, now.AddHours(-3), now.AddHours(-1), deleted: true);
        var middle = Document(session, now.AddHours(-2), now.AddHours(-1));
        await using var db = Context();
        db.ParkingSessions.AddRange(session, other);
        db.LostTicketDocuments.AddRange(newest, oldest, middle, Document(other, now, now.AddDays(10)));
        await db.SaveChangesAsync();

        var rows = await new LostTicketDocumentRepository(db).GetBySessionAsync(session.Id);

        Assert.Equal(new[] { oldest.Id, middle.Id, newest.Id }, rows.Select(x => x.Id));
        Assert.Contains(rows, x => x.DeletedAtUtc != null);
    }

    /// <summary>
    /// Verifies that <see cref="LostTicketDocumentRepository.GetValidIdsAsync"/> returns only unexpired, undeleted
    /// documents belonging to the session, rejecting both past-expired and exact-boundary expired documents.
    /// </summary>
    /// <returns>The asynchronous assertion task.</returns>
    [Fact]
    public async Task GetValidIdsAsync_IgnoresExpiredExactlyExpiredDeletedAndOtherSessionDocuments()
    {
        var now = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        var session = Session("51A11111", "A01");
        var other = Session("51A22222", "A02");

        var valid = Document(session, now.AddHours(-2), now.AddSeconds(1));
        var exactlyExpired = Document(session, now.AddHours(-2), now);
        var pastExpired = Document(session, now.AddHours(-3), now.AddSeconds(-1));
        var deleted = Document(session, now.AddHours(-2), now.AddDays(5), deleted: true);
        var otherSession = Document(other, now.AddHours(-1), now.AddDays(5));

        await using var db = Context();
        db.ParkingSessions.AddRange(session, other);
        db.LostTicketDocuments.AddRange(valid, exactlyExpired, pastExpired, deleted, otherSession);
        await db.SaveChangesAsync();

        var repo = new LostTicketDocumentRepository(db);
        var validIds = await repo.GetValidIdsAsync(
            session.Id,
            [valid.Id, exactlyExpired.Id, pastExpired.Id, deleted.Id, otherSession.Id, Guid.NewGuid()],
            now);

        Assert.Single(validIds);
        Assert.Contains(valid.Id, validIds);
        Assert.DoesNotContain(exactlyExpired.Id, validIds);
        Assert.DoesNotContain(pastExpired.Id, validIds);
        Assert.DoesNotContain(deleted.Id, validIds);
        Assert.DoesNotContain(otherSession.Id, validIds);
    }
}
