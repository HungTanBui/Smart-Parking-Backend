using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Persistence.Context;
using SmartParking.Session.Persistence.Repositories;
using SmartParking.Session.Persistence.Repositories.BaseRepository;

namespace SmartParking.Session.Tests;

public class SessionPersistenceTests : IDisposable
{
    private readonly string _dbName;
    private readonly string _connectionString;
    private readonly DbContextOptions<SessionDbContext> _options;

    public SessionPersistenceTests()
    {
        _dbName = $"Test_SessionDb_{Guid.NewGuid():N}";
        _connectionString = $"Server=(localdb)\\MSSQLLocalDB;Database={_dbName};Trusted_Connection=True;MultipleActiveResultSets=true";
        _options = new DbContextOptionsBuilder<SessionDbContext>()
            .UseSqlServer(_connectionString)
            .Options;

        using var context = new SessionDbContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        try
        {
            using var context = new SessionDbContext(_options);
            context.Database.EnsureDeleted();
        }
        catch
        {
            // Ignore teardown errors
        }
    }

    private ParkingSession CreateSampleSession(Guid? lotId = null, string plate = "51A-12345", string slot = "A-01", Guid? ownerId = null)
    {
        var id = Guid.NewGuid();
        var parkingLotId = lotId ?? Guid.NewGuid();
        var slotId = Guid.NewGuid();
        return ParkingSession.CreateCheckIn(
            id: id,
            parkingLotId: parkingLotId,
            slotId: slotId,
            slotCode: slot,
            entryLicensePlate: plate,
            entryFullImagePath: "/img/entry.jpg",
            entryCroppedPlatePath: "/img/crop.jpg",
            entryConfidence: 98.5,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            ownerUserId: ownerId);
    }

    [Fact]
    public async Task ParkingSessionRepository_ShouldExecuteAllMethods()
    {
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var session = CreateSampleSession(lotId, "51A-99999", "B-10", ownerId);

        // 1. AddAsync & UnitOfWork
        using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);
            var uow = new UnitOfWork(context);

            await repo.AddAsync(session);
            var saved = await uow.SaveChangesAsync();
            Assert.True(saved > 0);
        }

        // 2. GetByIdAsync
        using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);
            var loaded = await repo.GetByIdAsync(session.Id);
            Assert.NotNull(loaded);
            Assert.Equal("51A-99999", loaded.EntryLicensePlate);
            Assert.Equal(ParkingSessionStatus.Active, loaded.Status);

            var missing = await repo.GetByIdAsync(Guid.NewGuid());
            Assert.Null(missing);
        }

        // 3. GetActiveByNormalizedPlateAsync
        using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);
            var foundWithoutLot = await repo.GetActiveByNormalizedPlateAsync("51A99999");
            Assert.NotNull(foundWithoutLot);

            var foundWithLot = await repo.GetActiveByNormalizedPlateAsync("51A99999", lotId);
            Assert.NotNull(foundWithLot);

            var notFoundWrongLot = await repo.GetActiveByNormalizedPlateAsync("51A99999", Guid.NewGuid());
            Assert.Null(notFoundWrongLot);
        }

        // 4. GetActiveBySlotCodeAsync
        using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);
            var foundExact = await repo.GetActiveBySlotCodeAsync("B-10", lotId);
            Assert.NotNull(foundExact);

            var foundEndsWith = await repo.GetActiveBySlotCodeAsync("10", lotId);
            Assert.NotNull(foundEndsWith);

            var notFoundSlot = await repo.GetActiveBySlotCodeAsync("Z-99", lotId);
            Assert.Null(notFoundSlot);
        }

        // 5. GetLatestActiveAsync
        using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);
            var latestWithLot = await repo.GetLatestActiveAsync(lotId);
            Assert.NotNull(latestWithLot);

            var latestNoLot = await repo.GetLatestActiveAsync(null);
            Assert.NotNull(latestNoLot);

            var latestEmpty = await repo.GetLatestActiveAsync(Guid.NewGuid());
            Assert.Null(latestEmpty);
        }

        // 6. GetActiveSessionsAsync
        using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);
            var activeLot = await repo.GetActiveSessionsAsync(lotId);
            Assert.Single(activeLot);

            var activeAll = await repo.GetActiveSessionsAsync(null);
            Assert.NotEmpty(activeAll);
        }

        // 7. GetByOwnerUserIdAsync
        using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);
            var byOwner = await repo.GetByOwnerUserIdAsync(ownerId);
            Assert.Single(byOwner);

            var emptyOwner = await repo.GetByOwnerUserIdAsync(Guid.NewGuid());
            Assert.Empty(emptyOwner);
        }

        // 8. GetHistoryPagedAsync
        using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);

            // Status filter: active
            var (activeItems, activeCount) = await repo.GetHistoryPagedAsync(null, "active", lotId, 1, 10);
            Assert.Equal(1, activeCount);
            Assert.Single(activeItems);

            // Search query matching plate
            var (searchItems, searchCount) = await repo.GetHistoryPagedAsync("51A99999", null, null, 1, 10);
            Assert.Equal(1, searchCount);
            Assert.Single(searchItems);

            // Search query matching slot
            var (slotItems, slotCount) = await repo.GetHistoryPagedAsync("B-10", null, null, 1, 10);
            Assert.Equal(1, slotCount);

            // Status filter: all / completed
            var (completedItems, completedCount) = await repo.GetHistoryPagedAsync(null, "completed", lotId, 1, 10);
            Assert.Equal(0, completedCount);

            var (allItems, allCount) = await repo.GetHistoryPagedAsync(null, "all", lotId, 1, 10);
            Assert.Equal(1, allCount);
        }

        // 9. UpdateAsync (complete check-out)
        using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);
            var uow = new UnitOfWork(context);

            var loaded = await repo.GetByIdAsync(session.Id);
            Assert.NotNull(loaded);
            loaded.CompleteCheckOut("51A-99999", "/img/exit.jpg", null, 99.0);

            await repo.UpdateAsync(loaded);
            await uow.SaveChangesAsync();
        }

        // Verify updated state
        using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);
            var loaded = await repo.GetByIdAsync(session.Id);
            Assert.NotNull(loaded);
            Assert.Equal(ParkingSessionStatus.Completed, loaded.Status);
        }
    }

    /// <summary>Moves a newly checked-out older session ahead of newer entries before taking the requested page.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task History_MovesAnOlderSessionToPageOneWhenItChecksOut()
    {
        var lotId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var old = ParkingSession.CreateCheckIn(Guid.NewGuid(), lotId, Guid.NewGuid(), "A01", "51A12345",
            "/entry.jpg", null, 99, true, SessionPricingSnapshot.Default, entryTimeUtc: now.AddHours(-3));
        var recent = ParkingSession.CreateCheckIn(Guid.NewGuid(), lotId, Guid.NewGuid(), "A02", "51A12346",
            "/entry.jpg", null, 99, true, SessionPricingSnapshot.Default, entryTimeUtc: now.AddHours(-1));
        await using var context = new SessionDbContext(_options);
        context.ParkingSessions.AddRange(old, recent);
        await context.SaveChangesAsync();
        var repo = new ParkingSessionRepository(context);

        var before = await repo.GetHistoryPagedAsync(null, null, lotId, 2, 1);
        Assert.Equal(old.Id, Assert.Single(before.Items).Id);

        old.CompleteCheckOut("51A12345", null, null, 99, exitTimeUtc: now);
        await context.SaveChangesAsync();
        var after = await repo.GetHistoryPagedAsync(null, null, lotId, 1, 1);
        Assert.Equal(old.Id, Assert.Single(after.Items).Id);
    }

    [Fact]
    public async Task GenericRepository_ShouldExecuteAllMethods()
    {
        var lotId = Guid.NewGuid();
        var session1 = CreateSampleSession(lotId, "29A-11111", "C-01");
        var session2 = CreateSampleSession(lotId, "29A-22222", "C-02");

        using (var context = new SessionDbContext(_options))
        {
            var genericRepo = new GenericRepository<ParkingSession>(context);
            await genericRepo.AddAsync(session1);
            await context.SaveChangesAsync();
        }

        using (var context = new SessionDbContext(_options))
        {
            var genericRepo = new GenericRepository<ParkingSession>(context);
            await genericRepo.AddRangeAsync([session2]);
            await context.SaveChangesAsync();

            var count = await genericRepo.Query().CountAsync();
            Assert.Equal(2, count);

            var item = await genericRepo.Query().FirstOrDefaultAsync(x => x.Id == session1.Id);
            Assert.NotNull(item);
            genericRepo.Update(item);
            await context.SaveChangesAsync();

            genericRepo.Remove(item);
            await context.SaveChangesAsync();

            var countAfter = await genericRepo.Query().CountAsync();
            Assert.Equal(1, countAfter);
        }
    }
}

