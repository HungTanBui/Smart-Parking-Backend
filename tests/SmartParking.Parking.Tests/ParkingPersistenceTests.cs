using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Infrastructure.Persistence.Repositories;
using SmartParking.Parking.Persistence.Repositories.BaseRepository;
using Xunit;

namespace SmartParking.Parking.Tests;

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
}

