using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Infrastructure.Persistence.Repositories;
using SmartParking.Parking.Persistence.Repositories.BaseRepository;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests;

/// <summary>
/// Persistence integration tests exercising EF Core repositories and <see cref="UnitOfWork"/> against an isolated LocalDB database.
/// </summary>
[Collection(IsolatedDatabaseCollection.Name)]
public class ParkingPersistenceTests : IDisposable
{
    private readonly string _dbName;
    private readonly string _connectionString;
    private readonly DbContextOptions<ParkingDbContext> _options;

    public ParkingPersistenceTests()
    {
        _dbName = $"Test_ParkingDb_{Guid.NewGuid():N}";
        _connectionString = $"Server=(localdb)\\MSSQLLocalDB;Database={_dbName};Trusted_Connection=True;MultipleActiveResultSets=true";
        _options = new DbContextOptionsBuilder<ParkingDbContext>()
            .UseSqlServer(_connectionString)
            .Options;

        using var context = new ParkingDbContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        try
        {
            using var context = new ParkingDbContext(_options);
            context.Database.EnsureDeleted();
        }
        catch
        {
            // Ignore teardown errors
        }
    }

    [Fact]
    public async Task Repositories_And_UnitOfWork_ShouldPerformAllCrudOperations()
    {
        using var context = new ParkingDbContext(_options);
        var lotRepo = new ParkingLotRepository(context);
        var floorRepo = new ParkingFloorRepository(context);
        var zoneRepo = new ParkingZoneRepository(context);
        var slotRepo = new ParkingSlotRepository(context);
        var uow = new UnitOfWork(context);

        // 1. Add and Query ParkingLot
        var lot = ParkingLot.Create("LOT-TEST-01", "Lot Test Name", "123 Test Street", 4);
        await lotRepo.AddAsync(lot);
        await uow.SaveChangesAsync();

        var fetchedLot = await lotRepo.GetByIdAsync(lot.Id);
        Assert.NotNull(fetchedLot);
        Assert.Equal("LOT-TEST-01", fetchedLot.Code);

        var byCode = await lotRepo.GetByCodeAsync("LOT-TEST-01");
        Assert.NotNull(byCode);

        var allLots = await lotRepo.GetAllAsync();
        Assert.NotEmpty(allLots);

        var facility = await lotRepo.GetFullFacilityDetailsAsync(lot.Id);
        Assert.NotNull(facility);

        // 2. Add and Query ParkingFloor
        var floor = ParkingFloor.Create(lot.Id, 1, "Floor 1", "F1", "F1", 0f);
        await floorRepo.AddAsync(floor);
        await uow.SaveChangesAsync();

        var fetchedFloor = await floorRepo.GetAsync(lot.Id, floor.Id);
        Assert.NotNull(fetchedFloor);
        Assert.Equal("Floor 1", fetchedFloor.Name);

        var floorsByLot = await floorRepo.GetByLotAsync(lot.Id);
        Assert.Single(floorsByLot);

        Assert.True(await floorRepo.FloorNumberExistsAsync(lot.Id, 1, null));
        Assert.False(await floorRepo.FloorNumberExistsAsync(lot.Id, 2, null));
        Assert.Equal(1, await floorRepo.CountByLotAsync(lot.Id));

        // 3. Add and Query ParkingZone
        var zone = ParkingZone.Create(lot.Id, floor.Id, "ZONE-A", "Zone A Description");
        await zoneRepo.AddAsync(zone);
        await uow.SaveChangesAsync();

        var fetchedZone = await zoneRepo.GetAsync(lot.Id, zone.Id);
        Assert.NotNull(fetchedZone);
        Assert.Equal("ZONE-A", fetchedZone.ZoneCode);

        var zonesByFloor = await zoneRepo.GetByFloorAsync(floor.Id);
        Assert.Single(zonesByFloor);

        var zonesByLot = await zoneRepo.GetByLotAsync(lot.Id);
        Assert.Single(zonesByLot);

        Assert.True(await zoneRepo.ZoneCodeExistsAsync(lot.Id, "ZONE-A"));
        Assert.False(await zoneRepo.ZoneCodeExistsAsync(lot.Id, "ZONE-B"));

        // 4. Add and Query ParkingSlot
        var slot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "F1-A01", 1, 10f, 10f, 0f, 0f, SlotType.Standard);
        await slotRepo.AddAsync(slot);
        await uow.SaveChangesAsync();

        var fetchedSlot = await slotRepo.GetByIdAsync(slot.Id);
        Assert.NotNull(fetchedSlot);
        Assert.Equal("F1-A01", fetchedSlot.SlotCode);

        var bySlotCode = await slotRepo.GetByCodeAsync("F1-A01");
        Assert.NotNull(bySlotCode);

        var slotsByFloor = await slotRepo.GetSlotsByFloorAsync(floor.Id);
        Assert.Single(slotsByFloor);

        var slotsByFloorNum = await slotRepo.GetSlotsByFloorNumberAsync(1);
        Assert.Single(slotsByFloorNum);

        var allSlots = await slotRepo.GetAllSlotsAsync();
        Assert.Single(allSlots);

        var slotsByLot = await slotRepo.GetSlotsByLotAsync(lot.Id);
        Assert.Single(slotsByLot);

        var slotsOfLot = await slotRepo.GetSlotsOfLotAsync(lot.Id, 1);
        Assert.Single(slotsOfLot);

        var slotsByZone = await slotRepo.GetByZoneAsync(zone.Id);
        Assert.Single(slotsByZone);

        var slotInLot = await slotRepo.GetInLotAsync(lot.Id, slot.Id);
        Assert.NotNull(slotInLot);

        var slotByIds = await slotRepo.GetByIdsInLotAsync(lot.Id, new[] { slot.Id });
        Assert.Single(slotByIds);

        var trackedSlots = await slotRepo.GetTrackedByFloorInLotAsync(lot.Id, floor.Id);
        Assert.Single(trackedSlots);

        var byCodeInLot = await slotRepo.GetByCodeInLotAsync(lot.Id, "F1-A01");
        Assert.NotNull(byCodeInLot);

        Assert.Equal(1, await slotRepo.CountByCodeAsync("F1-A01"));
        Assert.Equal(1, await slotRepo.CountByLotAsync(lot.Id));
        Assert.Equal(1, await slotRepo.CountByFloorAsync(floor.Id));
        Assert.Equal(1, await slotRepo.CountByZoneAsync(zone.Id));

        var countByZoneDict = await slotRepo.CountByZoneOfLotAsync(lot.Id);
        Assert.Equal(1, countByZoneDict[zone.Id]);

        var countAvailable = await slotRepo.GetCountByStatusAsync(lot.Id, SlotStatus.Available);
        Assert.Equal(1, countAvailable);

        var lotCountsMap = await slotRepo.GetStatusCountsByLotsAsync(new[] { lot.Id });
        Assert.True(lotCountsMap.ContainsKey(lot.Id));

        var codesIncDeleted = await slotRepo.GetCodesIncludingDeletedAsync(lot.Id, "F1");
        Assert.Contains("F1-A01", codesIncDeleted);

        // Update slot
        slot.UpdateStatus(SlotStatus.Occupied, "29A-12345");
        await slotRepo.UpdateAsync(slot);
        await uow.SaveChangesAsync();

        var updatedSlot = await slotRepo.GetByIdAsync(slot.Id);
        Assert.Equal(SlotStatus.Occupied, updatedSlot!.Status);
        Assert.Equal("29A-12345", updatedSlot.CurrentPlateNumber);
    }

    [Fact]
    public async Task GenericRepository_ShouldExecuteAllStandardOperations()
    {
        using var context = new ParkingDbContext(_options);
        var genericRepo = new GenericRepository<ParkingLot>(context);
        var uow = new UnitOfWork(context);

        var initialCount = await genericRepo.Query().CountAsync();

        var l1 = ParkingLot.Create("LOT-GEN-1", "Gen Lot 1", "Address 1");
        var l2 = ParkingLot.Create("LOT-GEN-2", "Gen Lot 2", "Address 2");

        await genericRepo.AddRangeAsync(new List<ParkingLot> { l1, l2 });
        await uow.SaveChangesAsync();

        Assert.Equal(initialCount + 2, await genericRepo.Query().CountAsync());
        Assert.Equal(initialCount + 2, await genericRepo.QueryIncludingDeleted().CountAsync());

        var l3 = ParkingLot.Create("LOT-GEN-3", "Gen Lot 3", "Address 3");
        await genericRepo.AddAsync(l3);
        await uow.SaveChangesAsync();

        genericRepo.Update(l3);
        await uow.SaveChangesAsync();

        genericRepo.Remove(l2);
        genericRepo.Remove(l3);
        await uow.SaveChangesAsync();

        Assert.Equal(initialCount + 1, await genericRepo.Query().CountAsync());
    }

    /// <summary>
    /// Verifies that <see cref="ParkingSlotRepository.GetExpiredReservedSlotsAsync"/> returns only
    /// <see cref="SlotStatus.Reserved"/> slots whose <see cref="ParkingSlot.ReservedUntil"/> has elapsed,
    /// while excluding manual holds without an expiration, active holds, occupied slots, and available slots.
    /// </summary>
    [Fact]
    public async Task GetExpiredReservedSlotsAsync_ShouldReturnOnlyReservedSlotsPastReservedUntil()
    {
        using var context = new ParkingDbContext(_options);
        var lotRepo = new ParkingLotRepository(context);
        var floorRepo = new ParkingFloorRepository(context);
        var zoneRepo = new ParkingZoneRepository(context);
        var slotRepo = new ParkingSlotRepository(context);
        var uow = new UnitOfWork(context);

        var lot = ParkingLot.Create("LOT-EXP-01", "Expired Hold Lot", "123 Expiry St", 1);
        await lotRepo.AddAsync(lot);
        var floor = ParkingFloor.Create(lot.Id, 0, "Ground", "G", "G", 0f);
        await floorRepo.AddAsync(floor);
        var zone = ParkingZone.Create(lot.Id, floor.Id, "ZONE-A", "Zone A");
        await zoneRepo.AddAsync(zone);

        var nowUtc = new DateTime(2026, 11, 23, 2, 0, 0, DateTimeKind.Utc);
        var expiredSlot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "A02", 2, 0, 0, 0, 0);
        expiredSlot.MarkAsReserved(Guid.NewGuid(), "30F-883.68", nowUtc.AddMinutes(-10));

        var manualHoldSlot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "A03", 3, 0, 0, 0, 0);
        manualHoldSlot.UpdateStatus(SlotStatus.Reserved, null, null, null);

        var activeHoldSlot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "A04", 4, 0, 0, 0, 0);
        activeHoldSlot.MarkAsReserved(Guid.NewGuid(), "51A-222.22", nowUtc.AddMinutes(30));

        var occupiedSlot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "A05", 5, 0, 0, 0, 0);
        occupiedSlot.UpdateStatus(SlotStatus.Occupied, "51A-333.33", Guid.NewGuid(), nowUtc.AddMinutes(-10));

        var availableSlot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "A06", 6, 0, 0, 0, 0);

        await slotRepo.AddRangeAsync(new[] { expiredSlot, manualHoldSlot, activeHoldSlot, occupiedSlot, availableSlot });
        await uow.SaveChangesAsync();

        var results = await slotRepo.GetExpiredReservedSlotsAsync(nowUtc);

        var matched = Assert.Single(results);
        Assert.Equal(expiredSlot.Id, matched.Id);
        Assert.NotNull(matched.Floor);
        Assert.NotNull(matched.Zone);
    }

    /// <summary>
    /// Verifies that <see cref="ParkingSlotRepository.TryAcquireOrExtendHoldSqlAsync"/> enforces
    /// reservation ownership atomically in SQL across acquisition, conflicting reservation rejection,
    /// extension, legacy hold adoption, and post-expiry takeover.
    /// </summary>
    [Fact]
    public async Task TryAcquireOrExtendHoldSqlAsync_ShouldEnforceReservationOwnershipAtomically()
    {
        var nowUtc = new DateTime(2026, 11, 23, 3, 0, 0, DateTimeKind.Utc);
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        var resA = Guid.NewGuid();
        var resB = Guid.NewGuid();

        ParkingSlot slot;
        ParkingSlot legacySlot;
        using (var setupCtx = new ParkingDbContext(_options))
        {
            var lot = ParkingLot.Create("LOT-SQL-HOLD", "SQL Hold Lot", "123 SQL St", 1);
            await setupCtx.ParkingLots.AddAsync(lot);
            var floor = ParkingFloor.Create(lot.Id, 0, "Ground", "G", "G", 0f);
            await setupCtx.ParkingFloors.AddAsync(floor);
            var zone = ParkingZone.Create(lot.Id, floor.Id, "ZONE-A", "Zone A");
            await setupCtx.ParkingZones.AddAsync(zone);

            slot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "A01", 1, 0, 0, 0, 0);
            legacySlot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "A02", 2, 0, 0, 0, 0);
            legacySlot.MarkAsReserved(userA, "51A-111.11", nowUtc.AddMinutes(10), reservationId: null);

            await setupCtx.ParkingSlots.AddRangeAsync(slot, legacySlot);
            await setupCtx.SaveChangesAsync();
        }

        using (var actCtx = new ParkingDbContext(_options))
        {
            var repo = new ParkingSlotRepository(actCtx);

            var acquiredA = await repo.TryAcquireOrExtendHoldSqlAsync(
                slot.Id, resA, userA, "51A-222.22", null, nowUtc.AddMinutes(15), nowUtc);
            Assert.Equal(true, acquiredA);

            var rejectedB = await repo.TryAcquireOrExtendHoldSqlAsync(
                slot.Id, resB, userB, "51A-333.33", null, nowUtc.AddMinutes(20), nowUtc);
            Assert.Equal(false, rejectedB);

            var extendedA = await repo.TryAcquireOrExtendHoldSqlAsync(
                slot.Id, resA, userA, "51A-222.22", null, nowUtc.AddMinutes(30), nowUtc);
            Assert.Equal(true, extendedA);

            var rejectedLegacyWrongPlate = await repo.TryAcquireOrExtendHoldSqlAsync(
                legacySlot.Id, resB, userA, "51A-999.99", "51A-999.99", nowUtc.AddMinutes(20), nowUtc);
            Assert.Equal(false, rejectedLegacyWrongPlate);

            var rejectedLegacyWrongUser = await repo.TryAcquireOrExtendHoldSqlAsync(
                legacySlot.Id, resB, userB, "51A-111.11", "51A-111.11", nowUtc.AddMinutes(20), nowUtc);
            Assert.Equal(false, rejectedLegacyWrongUser);

            var adoptedLegacy = await repo.TryAcquireOrExtendHoldSqlAsync(
                legacySlot.Id, resA, userA, "51A-111.11", "51A-111.11", nowUtc.AddMinutes(25), nowUtc);
            Assert.Equal(true, adoptedLegacy);

            var afterExpiryUtc = nowUtc.AddMinutes(35);
            var takeoverB = await repo.TryAcquireOrExtendHoldSqlAsync(
                slot.Id, resB, userB, "51A-333.33", null, afterExpiryUtc.AddMinutes(15), afterExpiryUtc);
            Assert.Equal(true, takeoverB);
        }

        using var verifyCtx = new ParkingDbContext(_options);
        var updatedSlot = await verifyCtx.ParkingSlots.AsNoTracking().SingleAsync(s => s.Id == slot.Id);
        var updatedLegacy = await verifyCtx.ParkingSlots.AsNoTracking().SingleAsync(s => s.Id == legacySlot.Id);

        Assert.Equal(SlotStatus.Reserved, updatedSlot.Status);
        Assert.Equal(resB, updatedSlot.ReservedByReservationId);
        Assert.Equal(userB, updatedSlot.ReservedByUserId);
        Assert.Equal(SlotStatus.Reserved, updatedLegacy.Status);
        Assert.Equal(resA, updatedLegacy.ReservedByReservationId);
    }

    /// <summary>
    /// Verifies that <see cref="ParkingSlotRepository.TryReleaseHoldSqlAsync"/> and
    /// <see cref="ParkingSlotRepository.TryReleaseExpiredHoldSqlAsync"/> only release holds that match
    /// the expected reservation ownership and unextended expiration timestamp.
    /// </summary>
    [Fact]
    public async Task TryReleaseHoldSqlAsync_And_TryReleaseExpiredHoldSqlAsync_ShouldEnforceOwnershipAndExpiry()
    {
        var nowUtc = new DateTime(2026, 11, 23, 4, 0, 0, DateTimeKind.Utc);
        var userA = Guid.NewGuid();
        var resA = Guid.NewGuid();
        var resB = Guid.NewGuid();

        ParkingSlot heldSlot;
        ParkingSlot occupiedSlot;
        using (var setupCtx = new ParkingDbContext(_options))
        {
            var lot = ParkingLot.Create("LOT-SQL-REL", "SQL Release Lot", "456 SQL St", 1);
            await setupCtx.ParkingLots.AddAsync(lot);
            var floor = ParkingFloor.Create(lot.Id, 0, "Ground", "G", "G", 0f);
            await setupCtx.ParkingFloors.AddAsync(floor);
            var zone = ParkingZone.Create(lot.Id, floor.Id, "ZONE-A", "Zone A");
            await setupCtx.ParkingZones.AddAsync(zone);

            heldSlot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "A01", 1, 0, 0, 0, 0);
            heldSlot.MarkAsReserved(userA, "51A-222.22", nowUtc.AddMinutes(20), resA);

            occupiedSlot = ParkingSlot.Create(lot.Id, floor.Id, zone.Id, "A02", 2, 0, 0, 0, 0);
            occupiedSlot.UpdateStatus(SlotStatus.Occupied, "51A-444.44", userA, nowUtc.AddHours(1));

            await setupCtx.ParkingSlots.AddRangeAsync(heldSlot, occupiedSlot);
            await setupCtx.SaveChangesAsync();
        }

        using (var actCtx = new ParkingDbContext(_options))
        {
            var repo = new ParkingSlotRepository(actCtx);

            var wrongOwnerRelease = await repo.TryReleaseHoldSqlAsync(
                heldSlot.Id, resB, null, SlotStatus.Available, nowUtc);
            Assert.Equal(false, wrongOwnerRelease);

            var occupiedRelease = await repo.TryReleaseHoldSqlAsync(
                occupiedSlot.Id, resA, null, SlotStatus.Available, nowUtc);
            Assert.Equal(false, occupiedRelease);

            var validRelease = await repo.TryReleaseHoldSqlAsync(
                heldSlot.Id, resA, null, SlotStatus.Available, nowUtc);
            Assert.Equal(true, validRelease);

            var staleExpiry = nowUtc.AddMinutes(-5);
            var extendedExpiry = nowUtc.AddMinutes(25);
            await repo.TryAcquireOrExtendHoldSqlAsync(heldSlot.Id, resA, userA, "51A-222.22", null, staleExpiry, nowUtc.AddMinutes(-10));
            await repo.TryAcquireOrExtendHoldSqlAsync(heldSlot.Id, resA, userA, "51A-222.22", null, extendedExpiry, nowUtc);

            var staleCleanup = await repo.TryReleaseExpiredHoldSqlAsync(
                heldSlot.Id, resA, staleExpiry, nowUtc, SlotStatus.Available);
            Assert.Equal(false, staleCleanup);

            var validCleanup = await repo.TryReleaseExpiredHoldSqlAsync(
                heldSlot.Id, resA, extendedExpiry, nowUtc.AddMinutes(30), SlotStatus.Available);
            Assert.Equal(true, validCleanup);
        }

        using var verifyCtx = new ParkingDbContext(_options);
        var finalHeld = await verifyCtx.ParkingSlots.AsNoTracking().SingleAsync(s => s.Id == heldSlot.Id);
        var finalOccupied = await verifyCtx.ParkingSlots.AsNoTracking().SingleAsync(s => s.Id == occupiedSlot.Id);

        Assert.Equal(SlotStatus.Available, finalHeld.Status);
        Assert.Null(finalHeld.ReservedByReservationId);
        Assert.Equal(SlotStatus.Occupied, finalOccupied.Status);
    }

    private sealed class ThrowConcurrencyOnSaveInterceptor : SaveChangesInterceptor
    {
        private readonly int _failOnCall;
        private int _calls;

        /// <summary>Initializes an interceptor that throws <see cref="DbUpdateConcurrencyException"/> on the specified save call.</summary>
        /// <param name="failOnCall">1-based SaveChanges call index to fail on.</param>
        public ThrowConcurrencyOnSaveInterceptor(int failOnCall) => _failOnCall = failOnCall;

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            _calls++;
            if (_calls == _failOnCall)
            {
                throw new DbUpdateConcurrencyException("Simulated concurrency failure");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    /// <summary>
    /// Verifies <see cref="ParkingPolicyRepository.PublishDraftAsync"/> detaches both draft and current entities
    /// on failure, and <see cref="ParkingPolicyRepository.GetPublishedHistoryAsync"/> rejects rows with null publish timestamps.
    /// </summary>
    [Fact]
    public async Task ParkingPolicyRepository_CoversDetachOnFailure_AndCorruptHistoryRow()
    {
        var lot = ParkingLot.Create("LOT-POL-REP", "Policy Repo Lot", "123 Policy St", 1);
        using (var setupCtx = new ParkingDbContext(_options))
        {
            await setupCtx.ParkingLots.AddAsync(lot);
            var draft1 = ParkingPolicyVersion.CreateDraft(lot.Id, 1, "Draft 1", [new PolicyClause("C1", "B1")], DateTime.UtcNow);
            await setupCtx.ParkingPolicyVersions.AddAsync(draft1);
            await setupCtx.SaveChangesAsync();
        }

        // 1. PublishDraftAsync failure when current == null -> Detach(draft) non-null, Detach(current) null
        var optsFail1 = new DbContextOptionsBuilder<ParkingDbContext>()
            .UseSqlServer(_connectionString)
            .AddInterceptors(new ThrowConcurrencyOnSaveInterceptor(1))
            .Options;
        using (var failCtx1 = new ParkingDbContext(optsFail1))
        {
            var repo = new ParkingPolicyRepository(failCtx1);
            await Assert.ThrowsAsync<ConcurrencyException>(() =>
                repo.PublishDraftAsync(lot.Id, Guid.NewGuid(), DateTime.UtcNow));
        }

        // 2. Publish real v1, create draft v2, then fail on second SaveChanges -> Detach(draft) and Detach(current) both non-null
        using (var ctx2 = new ParkingDbContext(_options))
        {
            var repo = new ParkingPolicyRepository(ctx2);
            (await repo.PublishDraftAsync(lot.Id, Guid.NewGuid(), DateTime.UtcNow)).Should().BeTrue();
            var draft2 = ParkingPolicyVersion.CreateDraft(lot.Id, 2, "Draft 2", [new PolicyClause("C2", "B2")], DateTime.UtcNow);
            await repo.AddVersionAsync(draft2);
            await ctx2.SaveChangesAsync();
        }

        var optsFail2 = new DbContextOptionsBuilder<ParkingDbContext>()
            .UseSqlServer(_connectionString)
            .AddInterceptors(new ThrowConcurrencyOnSaveInterceptor(2))
            .Options;
        using (var failCtx2 = new ParkingDbContext(optsFail2))
        {
            var repo = new ParkingPolicyRepository(failCtx2);
            await Assert.ThrowsAsync<ConcurrencyException>(() =>
                repo.PublishDraftAsync(lot.Id, Guid.NewGuid(), DateTime.UtcNow));
        }

        // 3. Corrupt published row with null PublishedAtUtc -> GetPublishedHistoryAsync throws InvalidOperationException
        using (var corruptCtx = new ParkingDbContext(_options))
        {
            await corruptCtx.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE ParkingPolicyVersions SET PublishedAtUtc = NULL WHERE ParkingLotId = {lot.Id} AND Status = {(byte)ParkingPolicyStatus.Published}");

            var repo = new ParkingPolicyRepository(corruptCtx);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.GetPublishedHistoryAsync(lot.Id));
        }
    }

    /// <summary>
    /// Verifies that <see cref="ParkingLotRepository.GetFacilitySummaryAsync"/> skips inactive lots
    /// when selecting the default lot, and returns <c>null</c> when all lots are inactive.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Fact]
    public async Task GetFacilitySummaryAsync_DefaultLookup_NeverSelectsInactiveLot()
    {
        var inactiveOlder = ParkingLot.Create("LOT-OLD", "Inactive Old", "Addr 1");
        inactiveOlder.Deactivate(Guid.NewGuid());
        var activeNewer = ParkingLot.Create("LOT-NEW", "Active New", "Addr 2");

        using (var db = new ParkingDbContext(_options))
        {
            await db.ParkingLots.AddAsync(inactiveOlder);
            await db.SaveChangesAsync();
            await Task.Delay(15);
            await db.ParkingLots.AddAsync(activeNewer);
            await db.SaveChangesAsync();
        }

        using (var db = new ParkingDbContext(_options))
        {
            var repo = new ParkingLotRepository(db);
            var selected = await repo.GetFacilitySummaryAsync(null);
            selected.Should().NotBeNull();
            selected!.Id.Should().Be(activeNewer.Id);

            // Deactivate the remaining lot and verify default lookup returns null
            var tracked = await repo.GetForUpdateAsync(activeNewer.Id);
            tracked!.Deactivate(Guid.NewGuid());
            await db.SaveChangesAsync();
        }

        using (var db = new ParkingDbContext(_options))
        {
            var repo = new ParkingLotRepository(db);
            var selected = await repo.GetFacilitySummaryAsync(null);
            selected.Should().BeNull();
        }
    }
}

