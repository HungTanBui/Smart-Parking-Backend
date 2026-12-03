using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Application.DTOs;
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

        // 5. GetByOwnerUserIdAsync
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

    /// <summary>
    /// Finds a walk-in car by its ticket number at the exit: the whole code, or its last six characters when only one
    /// active ticket of the lot ends with them; finished sessions and other lots are ignored.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task TicketNumber_FindsTheActiveSession_ByWholeCodeOrUniqueShortForm()
    {
        var lotId = Guid.NewGuid();
        var day1 = new DateTime(2026, 11, 21, 2, 0, 0, DateTimeKind.Utc);
        var day2 = day1.AddDays(1);
        ParkingSession Make(string id, DateTime entry, string slot, string plate, Guid? lot = null) =>
            ParkingSession.CreateCheckIn(Guid.Parse(id), lot ?? lotId, Guid.NewGuid(), slot, plate,
                "/entry.jpg", null, 99, true, SessionPricingSnapshot.Default, entryTimeUtc: entry);
        var unique = Make("a1b2c3d4-0000-0000-0000-000000000001", day1, "T01", "51A11111");
        var twinA = Make("dddddd00-0000-0000-0000-000000000002", day1, "T02", "51A22222");
        var twinB = Make("dddddd11-0000-0000-0000-000000000003", day2, "T03", "51A33333");
        var finished = Make("eeeeee00-0000-0000-0000-000000000004", day1, "T04", "51A44444");
        var otherLot = Make("ffffff00-0000-0000-0000-000000000005", day1, "T05", "51A55555", Guid.NewGuid());
        finished.CompleteCheckOut("51A44444", null, null, 99, exitTimeUtc: day2);
        await using var context = new SessionDbContext(_options);
        context.ParkingSessions.AddRange(unique, twinA, twinB, finished, otherLot);
        await context.SaveChangesAsync();
        var repo = new ParkingSessionRepository(context);

        Assert.Equal(unique.Id, (await repo.GetActiveByTicketNumberAsync("SES-20261121-A1B2C3", lotId))?.Id);
        Assert.Equal(unique.Id, (await repo.GetActiveByTicketNumberAsync(" a1b2c3 ", lotId))?.Id);
        Assert.Equal(twinB.Id, (await repo.GetActiveByTicketNumberAsync(twinB.SessionCode.ToLowerInvariant(), lotId))?.Id);
        Assert.Null(await repo.GetActiveByTicketNumberAsync("DDDDDD", lotId)); // two active tickets end with it
        Assert.Null(await repo.GetActiveByTicketNumberAsync("EEEEEE", lotId)); // already left
        Assert.Null(await repo.GetActiveByTicketNumberAsync("FFFFFF", lotId)); // another lot
        Assert.Equal(otherLot.Id, (await repo.GetActiveByTicketNumberAsync("FFFFFF"))?.Id); // admin: any lot
        Assert.Null(await repo.GetActiveByTicketNumberAsync("A1B2", lotId));
        Assert.Null(await repo.GetActiveByTicketNumberAsync("51A11111", lotId)); // a plate is not a ticket number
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

    /// <summary>
    /// Verifies that <see cref="CheckoutSyncTask"/> persists in the same transaction as <see cref="ParkingSession"/>,
    /// supports due-task filtering, and clears pending status after reconciliation completes.
    /// </summary>
    [Fact]
    public async Task CheckoutSyncTask_ShouldPersistAtomicallyWithSession_AndFilterDueTasks()
    {
        var lotId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var entryUtc = new DateTime(2026, 11, 23, 5, 0, 0, DateTimeKind.Utc);
        var exitUtc = entryUtc.AddHours(2);
        var session = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "B05", "51H-555.66",
            "/img/entry.jpg", null, 98.0, true, SessionPricingSnapshot.Default,
            entryTimeUtc: entryUtc, reservationId: reservationId);

        using (var setupCtx = new SessionDbContext(_options))
        {
            var setupRepo = new ParkingSessionRepository(setupCtx);
            await setupRepo.AddAsync(session);
            await setupCtx.SaveChangesAsync();
        }

        using (var txCtx = new SessionDbContext(_options))
        {
            var sessionRepo = new ParkingSessionRepository(txCtx);
            var syncRepo = new CheckoutSyncTaskRepository(txCtx);
            var uow = new UnitOfWork(txCtx);

            var activeSession = await sessionRepo.GetByIdAsync(session.Id);
            Assert.NotNull(activeSession);
            activeSession!.CompleteCheckOut("51H-555.66", null, null, 98.0, exitTimeUtc: exitUtc, feePendingReconciliation: true);
            var task = CheckoutSyncTask.Create(
                activeSession.Id, lotId, activeSession.SlotId, activeSession.SlotCode, activeSession.EntryLicensePlate,
                reservationId, needsFeeReconciliation: true, needsSlotRelease: true, needsBookingCompletion: true, createdAtUtc: exitUtc);

            await sessionRepo.UpdateAsync(activeSession);
            await syncRepo.AddAsync(task);
            await uow.SaveChangesAsync();
        }

        using (var queryCtx = new SessionDbContext(_options))
        {
            var sessionRepo = new ParkingSessionRepository(queryCtx);
            var syncRepo = new CheckoutSyncTaskRepository(queryCtx);
            var uow = new UnitOfWork(queryCtx);

            var loadedSession = await sessionRepo.GetByIdAsync(session.Id);
            Assert.NotNull(loadedSession);
            Assert.True(loadedSession!.FeePendingReconciliation);
            Assert.Equal(exitUtc, loadedSession.ExitTimeUtc);

            var beforeDue = await syncRepo.GetDueTasksAsync(exitUtc.AddSeconds(-1));
            Assert.Empty(beforeDue);

            var dueTasks = await syncRepo.GetDueTasksAsync(exitUtc);
            var loadedTask = Assert.Single(dueTasks);
            Assert.Equal(session.Id, loadedTask.SessionId);

            loadedSession.ApplyReconciledFee(10_000, reservationId, "Reconciled", exitUtc.AddMinutes(1));
            loadedSession.MarkSlotReleased();
            loadedSession.MarkBookingCompleted();

            loadedTask.MarkFeeReconciled();
            loadedTask.MarkSlotReleased();
            loadedTask.MarkBookingCompleted();
            loadedTask.MarkAllCompleted(exitUtc.AddMinutes(1));

            await sessionRepo.UpdateAsync(loadedSession);
            await syncRepo.UpdateAsync(loadedTask);
            await uow.SaveChangesAsync();
        }

        using (var verifyCtx = new SessionDbContext(_options))
        {
            var syncRepo = new CheckoutSyncTaskRepository(verifyCtx);
            var sessionRepo = new ParkingSessionRepository(verifyCtx);

            var remainingDue = await syncRepo.GetDueTasksAsync(exitUtc.AddHours(1));
            Assert.Empty(remainingDue);

            var finalSession = await sessionRepo.GetByIdAsync(session.Id);
            Assert.NotNull(finalSession);
            Assert.False(finalSession!.FeePendingReconciliation);
            Assert.Equal(10_000, finalSession.TotalFeeVnd);
            Assert.True(finalSession.SlotReleased);
            Assert.True(finalSession.BookingCompleted);
        }
    }

    /// <summary>
    /// Verifies <see cref="ParkingSessionRepository.GetActiveSessionsWithOwnerAsync"/> and
    /// <see cref="ParkingSessionRepository.GetCompletedWithFeeAsync"/> filtering, ordering, limits, and <see cref="ParkingSession.BookedEndTimeUtc"/>.
    /// </summary>
    [Fact]
    public async Task Repository_GetActiveSessionsWithOwnerAndCompletedWithFee_ShouldFilterAndOrderCorrectly()
    {
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var baseUtc = new DateTime(2026, 11, 28, 8, 0, 0, DateTimeKind.Utc);
        var bookedEndUtc = baseUtc.AddHours(2);

        // Active with owner only (later entry)
        var activeOwner = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "D-01", "51A-100.01",
            "/img/1.jpg", null, 95, true, SessionPricingSnapshot.Default,
            ownerUserId: ownerId, entryTimeUtc: baseUtc.AddMinutes(30));

        // Active with BookedEndTimeUtc only (earlier entry)
        var activeBooked = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "D-02", "51A-100.02",
            "/img/2.jpg", null, 95, true, SessionPricingSnapshot.Default,
            ownerUserId: null, entryTimeUtc: baseUtc, reservationId: Guid.NewGuid(), bookedEndTimeUtc: bookedEndUtc);

        // Active walk-in without owner or booked end (excluded from GetActiveSessionsWithOwnerAsync)
        var activeWalkIn = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "D-03", "51A-100.03",
            "/img/3.jpg", null, 95, true, SessionPricingSnapshot.Default,
            ownerUserId: null, entryTimeUtc: baseUtc.AddMinutes(-10));

        // Completed with fee > 0, owner, reconciled (included in window)
        var completedValid1 = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "D-04", "51A-100.04",
            "/img/4.jpg", null, 95, true, SessionPricingSnapshot.Default,
            ownerUserId: ownerId, entryTimeUtc: baseUtc.AddHours(-3));
        completedValid1.CompleteCheckOut("51A-100.04", null, null, 95, exitTimeUtc: baseUtc.AddMinutes(10), overriddenFeeVnd: 20_000);

        var completedValid2 = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "D-05", "51A-100.05",
            "/img/5.jpg", null, 95, true, SessionPricingSnapshot.Default,
            ownerUserId: ownerId, entryTimeUtc: baseUtc.AddHours(-4));
        completedValid2.CompleteCheckOut("51A-100.05", null, null, 95, exitTimeUtc: baseUtc.AddMinutes(20), overriddenFeeVnd: 35_000);

        // Excluded: zero fee, no owner, pending reconciliation, out of window
        var completedZeroFee = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "D-06", "51A-100.06",
            "/img/6.jpg", null, 95, true, SessionPricingSnapshot.Default,
            ownerUserId: ownerId, entryTimeUtc: baseUtc.AddMinutes(5));
        completedZeroFee.CompleteCheckOut("51A-100.06", null, null, 95, exitTimeUtc: baseUtc.AddMinutes(12), overriddenFeeVnd: 0);

        var completedNoOwner = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "D-07", "51A-100.07",
            "/img/7.jpg", null, 95, true, SessionPricingSnapshot.Default,
            ownerUserId: null, entryTimeUtc: baseUtc.AddHours(-2));
        completedNoOwner.CompleteCheckOut("51A-100.07", null, null, 95, exitTimeUtc: baseUtc.AddMinutes(15), overriddenFeeVnd: 25_000);

        var completedPending = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "D-08", "51A-100.08",
            "/img/8.jpg", null, 95, true, SessionPricingSnapshot.Default,
            ownerUserId: ownerId, entryTimeUtc: baseUtc.AddHours(-2));
        completedPending.CompleteCheckOut("51A-100.08", null, null, 95, exitTimeUtc: baseUtc.AddMinutes(18), feePendingReconciliation: true);

        using (var setupCtx = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(setupCtx);
            foreach (var s in new[] { activeOwner, activeBooked, activeWalkIn, completedValid1, completedValid2, completedZeroFee, completedNoOwner, completedPending })
            {
                await repo.AddAsync(s);
            }
            await setupCtx.SaveChangesAsync();
        }

        using (var queryCtx = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(queryCtx);

            var activeResults = await repo.GetActiveSessionsWithOwnerAsync();
            Assert.Equal(2, activeResults.Count);
            Assert.Equal(activeBooked.Id, activeResults[0].Id);
            Assert.Equal(bookedEndUtc, activeResults[0].BookedEndTimeUtc);
            Assert.Equal(activeOwner.Id, activeResults[1].Id);

            var completedResults = await repo.GetCompletedWithFeeAsync(baseUtc, baseUtc.AddMinutes(25), 10);
            Assert.Equal(2, completedResults.Count);
            Assert.Equal(completedValid1.Id, completedResults[0].Id);
            Assert.Equal(completedValid2.Id, completedResults[1].Id);

            var limited = await repo.GetCompletedWithFeeAsync(baseUtc, baseUtc.AddMinutes(25), 1);
            Assert.Single(limited);
            Assert.Equal(completedValid1.Id, limited[0].Id);

            var empty = await repo.GetCompletedWithFeeAsync(baseUtc, baseUtc.AddMinutes(25), 0);
            Assert.Empty(empty);
        }
    }

    /// <summary>
    /// Verifies EF Core migrations apply cleanly on SQL Server LocalDB including <c>AddBookedEndTimeToParkingSession</c>.
    /// </summary>
    [Fact]
    public async Task SessionDbContext_MigrateAsync_AppliesAllMigrationsCleanly()
    {
        var dbName = $"Test_SessionMigrate_{Guid.NewGuid():N}";
        var conn = $"Server=(localdb)\\MSSQLLocalDB;Database={dbName};Trusted_Connection=True;MultipleActiveResultSets=true";
        var opts = new DbContextOptionsBuilder<SessionDbContext>().UseSqlServer(conn).Options;

        try
        {
            await using var ctx = new SessionDbContext(opts);
            await ctx.Database.MigrateAsync();

            var pending = await ctx.Database.GetPendingMigrationsAsync();
            Assert.Empty(pending);
        }
        finally
        {
            await using var cleanup = new SessionDbContext(opts);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    /// <summary>
    /// Verifies that LostTicket filtering excludes ordinary sessions and server-side sorting supports entryTime, exitTime, duration, and fee.
    /// </summary>
    [Fact]
    public async Task GetHistoryPagedAsync_FiltersLostTicketAndSortsBySupportedColumns()
    {
        var lotId = Guid.NewGuid();
        var baseEntry = new DateTime(2026, 12, 1, 1, 0, 0, DateTimeKind.Utc);
        var defaultPricing = SessionPricingSnapshot.Default;

        var sShort = ParkingSession.CreateCheckIn(Guid.NewGuid(), lotId, Guid.NewGuid(), "A-01", "51A-111.11", "/in/1.jpg", null, 98, true, defaultPricing, entryTimeUtc: baseEntry);
        sShort.CompleteCheckOut("51A-111.11", "/out/1.jpg", null, 99, exitTimeUtc: baseEntry.AddMinutes(30), overriddenFeeVnd: 30_000, feeSetManually: true);

        var sLost = ParkingSession.CreateCheckIn(Guid.NewGuid(), lotId, Guid.NewGuid(), "A-02", "51A-222.22", "/in/2.jpg", null, 98, true, defaultPricing, entryTimeUtc: baseEntry.AddHours(1));
        sLost.CompleteCheckOut("51A-222.22", "/out/2.jpg", null, 99, exitTimeUtc: baseEntry.AddHours(5), overriddenFeeVnd: 150_000, notes: "Khách mất vé: Đã kiểm tra CCCD", feeSetManually: true);

        var sActive = ParkingSession.CreateCheckIn(Guid.NewGuid(), lotId, Guid.NewGuid(), "A-03", "51A-333.33", "/in/3.jpg", null, 98, true, defaultPricing, entryTimeUtc: baseEntry.AddHours(2));

        await using (var context = new SessionDbContext(_options))
        {
            await context.ParkingSessions.AddRangeAsync(sShort, sLost, sActive);
            await context.SaveChangesAsync();
        }

        await using (var context = new SessionDbContext(_options))
        {
            var repo = new ParkingSessionRepository(context);

            var (lostItems, lostCount) = await repo.GetHistoryPagedAsync(null, "LostTicket", lotId, 1, 10);
            Assert.Equal(1, lostCount);
            Assert.Single(lostItems);
            Assert.Equal(sLost.Id, lostItems[0].Id);
            Assert.True(SessionHistoryItemDto.From(lostItems[0]).HasLostTicket);

            var (entryAsc, _) = await repo.GetHistoryPagedAsync(null, "all", lotId, 1, 10, "entryTime", "asc");
            Assert.Equal(new[] { sShort.Id, sLost.Id, sActive.Id }, entryAsc.Select(x => x.Id).ToArray());

            var (entryDesc, _) = await repo.GetHistoryPagedAsync(null, "all", lotId, 1, 10, "entryTime", "desc");
            Assert.Equal(new[] { sActive.Id, sLost.Id, sShort.Id }, entryDesc.Select(x => x.Id).ToArray());

            var (exitAsc, _) = await repo.GetHistoryPagedAsync(null, "all", lotId, 1, 10, "exitTime", "asc");
            Assert.Equal(new[] { sShort.Id, sLost.Id, sActive.Id }, exitAsc.Select(x => x.Id).ToArray());

            var (exitDesc, _) = await repo.GetHistoryPagedAsync(null, "all", lotId, 1, 10, "exitTime", "desc");
            Assert.Equal(new[] { sLost.Id, sShort.Id, sActive.Id }, exitDesc.Select(x => x.Id).ToArray());

            var (feeAsc, _) = await repo.GetHistoryPagedAsync(null, "all", lotId, 1, 10, "fee", "asc");
            Assert.Equal(new[] { sActive.Id, sShort.Id, sLost.Id }, feeAsc.Select(x => x.Id).ToArray());

            var (feeDesc, _) = await repo.GetHistoryPagedAsync(null, "all", lotId, 1, 10, "fee", "desc");
            Assert.Equal(new[] { sLost.Id, sShort.Id, sActive.Id }, feeDesc.Select(x => x.Id).ToArray());

            var (durAsc, _) = await repo.GetHistoryPagedAsync(null, "completed", lotId, 1, 10, "duration", "asc");
            Assert.Equal(new[] { sShort.Id, sLost.Id }, durAsc.Select(x => x.Id).ToArray());

            var (durDesc, _) = await repo.GetHistoryPagedAsync(null, "completed", lotId, 1, 10, "duration", "desc");
            Assert.Equal(new[] { sLost.Id, sShort.Id }, durDesc.Select(x => x.Id).ToArray());
        }
    }

    /// <summary>
    /// Verifies atomic pre-expiry reminder claiming on SQL Server LocalDB:
    /// no duplicate across repeated runs/concurrent workers, aborts on checkout/cancel/extension,
    /// allows new reminder after extension, and does not mutate RowVersion so checkout commits cleanly.
    /// </summary>
    [Fact]
    public async Task PreExpiryReminderClaim_HandlesConcurrencyDeduplicationExtensionAndCheckoutRace()
    {
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var baseUtc = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);
        var bookedEndUtc = baseUtc.AddMinutes(10);

        var activeSession = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "E-01", "51A-777.77",
            "/img/e1.jpg", null, 98, true, SessionPricingSnapshot.Default,
            ownerUserId: ownerId, entryTimeUtc: baseUtc.AddHours(-1),
            reservationId: Guid.NewGuid(), bookedEndTimeUtc: bookedEndUtc);

        await using (var setupCtx = new SessionDbContext(_options))
        {
            setupCtx.ParkingSessions.Add(activeSession);
            await setupCtx.SaveChangesAsync();
        }

        // 1. Concurrent workers racing to claim the same milestone -> strictly 1 wins
        var claimResults = await Task.WhenAll(
            Task.Run(async () =>
            {
                await using var ctx = new SessionDbContext(_options);
                return await new ParkingSessionRepository(ctx).TryClaimPreExpiryReminderAsync(
                    activeSession.Id, bookedEndUtc, 15, baseUtc);
            }),
            Task.Run(async () =>
            {
                await using var ctx = new SessionDbContext(_options);
                return await new ParkingSessionRepository(ctx).TryClaimPreExpiryReminderAsync(
                    activeSession.Id, bookedEndUtc, 15, baseUtc);
            }));

        Assert.Equal(1, claimResults.Count(x => x));
        Assert.Equal(1, claimResults.Count(x => !x));

        // 2. Repeated run / restart sees already claimed milestone -> false
        await using (var recheckCtx = new SessionDbContext(_options))
        {
            var again = await new ParkingSessionRepository(recheckCtx).TryClaimPreExpiryReminderAsync(
                activeSession.Id, bookedEndUtc, 15, baseUtc.AddMinutes(1));
            Assert.False(again);
        }

        // 3. Simulating an already-loaded entity checking out AFTER reminder claimed: RowVersion must NOT conflict!
        await using (var checkoutCtx = new SessionDbContext(_options))
        {
            var loaded = await checkoutCtx.ParkingSessions.FirstAsync(x => x.Id == activeSession.Id);
            // Concurrent worker re-claims / releases while checkout is open: simulate extension vs checkout
            var extendedEndUtc = bookedEndUtc.AddHours(1);
            // Claim with stale bookedEndUtc returns false; and after extending, new milestone succeeds.
            await using (var staleCtx = new SessionDbContext(_options))
            {
                Assert.False(await new ParkingSessionRepository(staleCtx).TryClaimPreExpiryReminderAsync(
                    activeSession.Id, extendedEndUtc, 15, baseUtc.AddMinutes(2)));
            }

            // Checkout completes cleanly even after reminder tracking row existed
            loaded.CompleteCheckOut("51A-777.77", null, null, 99, exitTimeUtc: baseUtc.AddMinutes(2), overriddenFeeVnd: 0);
            await checkoutCtx.SaveChangesAsync();
        }

        // 4. After checkout completed, claiming MUST return false
        await using (var postCheckoutCtx = new SessionDbContext(_options))
        {
            Assert.False(await new ParkingSessionRepository(postCheckoutCtx).TryClaimPreExpiryReminderAsync(
                activeSession.Id, bookedEndUtc, 15, baseUtc.AddMinutes(3)));
        }

        // 5. Separate active session extended -> stale claim fails, new milestone claim succeeds, release clears it
        var extendable = ParkingSession.CreateCheckIn(
            Guid.NewGuid(), lotId, Guid.NewGuid(), "E-02", "51A-888.88",
            "/img/e2.jpg", null, 98, true, SessionPricingSnapshot.Default,
            ownerUserId: ownerId, entryTimeUtc: baseUtc.AddHours(-1),
            reservationId: Guid.NewGuid(), bookedEndTimeUtc: bookedEndUtc);

        await using (var ctx = new SessionDbContext(_options))
        {
            ctx.ParkingSessions.Add(extendable);
            await ctx.SaveChangesAsync();

            var repo = new ParkingSessionRepository(ctx);
            Assert.True(await repo.TryClaimPreExpiryReminderAsync(extendable.Id, bookedEndUtc, 15, baseUtc));

            var newEndUtc = bookedEndUtc.AddMinutes(60);
            extendable.ExtendBookedEndTime(newEndUtc);
            await ctx.SaveChangesAsync();

            // Stale bookedEndUtc rejected; new milestone accepted
            Assert.False(await repo.TryClaimPreExpiryReminderAsync(extendable.Id, bookedEndUtc, 15, baseUtc.AddMinutes(1)));
            Assert.True(await repo.TryClaimPreExpiryReminderAsync(extendable.Id, newEndUtc, 15, newEndUtc.AddMinutes(-10)));

            // Release on delivery failure removes claim so retry succeeds
            await repo.ReleasePreExpiryReminderClaimAsync(extendable.Id, newEndUtc, newEndUtc.AddMinutes(-10));
            Assert.True(await repo.TryClaimPreExpiryReminderAsync(extendable.Id, newEndUtc, 15, newEndUtc.AddMinutes(-9)));
        }
    }
}

