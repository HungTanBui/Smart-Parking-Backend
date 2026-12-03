using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Infrastructure.Persistence.Seed;
using SmartParking.Parking.Persistence;
using SmartParking.Shared.Contracts.Seed;

namespace SmartParking.Parking.Tests.ParkingStructure;

/// <summary>
/// The seeder only rebuilds an outdated seed lot that no admin has edited, and never touches other lots.
/// Uses its own LocalDB database.
/// </summary>
[Collection(SmartParking.Parking.Tests.Infrastructure.IsolatedDatabaseCollection.Name)]
public class ParkingSeederTests : IAsyncLifetime
{
    private const string DatabaseName = "SmartParking_Parking_Tests_Seed";

    private static ParkingDbContext NewContext() => new(new DbContextOptionsBuilder<ParkingDbContext>()
        .UseSqlServer(
            $@"Server=(localdb)\MSSQLLocalDB;Database={DatabaseName};Trusted_Connection=True;TrustServerCertificate=true;",
            b => b.MigrationsAssembly(typeof(ParkingDbContext).Assembly.FullName))
        .Options);

    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        db.Database.GetDbConnection().Database.Should().Be(DatabaseName);
        await db.Database.EnsureDeletedAsync();
        await ParkingDatabaseInitializer.MigrateAsync(db, isDevelopment: false, NullLogger.Instance);
        await ParkingDataSeeder.SeedAsync(db);
    }

    public async Task DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }

    private static async Task<(Guid LotId, int Slots)> SeedStateAsync()
    {
        await using var db = NewContext();
        var lot = await db.ParkingLots.SingleAsync(l => l.Code == ParkingDataSeeder.SeedLotCode);
        return (lot.Id, await db.ParkingSlots.IgnoreQueryFilters().CountAsync(s => s.ParkingLotId == lot.Id));
    }

    private static async Task AddExtraSlotToSeedAsync(bool markLotEdited)
    {
        await using var db = NewContext();
        var lot = await db.ParkingLots.SingleAsync(l => l.Code == ParkingDataSeeder.SeedLotCode);
        var zone = await db.ParkingZones.Include(z => z.Floor).FirstAsync(z => z.ParkingLotId == lot.Id && z.ZoneCode == "A");
        db.ParkingSlots.Add(ParkingSlot.Create(lot.Id, zone.FloorId, zone.Id, "G-A99", 99, 0, 0, 0, 0, SlotType.EV));
        if (markLotEdited)
        {
            lot.RecordStructureChange(4, ParkingDataSeeder.SeedSlotCount + 1, Guid.NewGuid());
        }

        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task EditedSeedLot_IsNeverRebuilt()
    {
        var (lotId, _) = await SeedStateAsync();
        await AddExtraSlotToSeedAsync(markLotEdited: true);

        await using (var db = NewContext())
        {
            await ParkingDataSeeder.SeedAsync(db);
        }

        var (lotIdAfter, slots) = await SeedStateAsync();
        lotIdAfter.Should().Be(lotId);
        slots.Should().Be(ParkingDataSeeder.SeedSlotCount + 1);
    }

    [Fact]
    public async Task OutdatedUneditedSeedLot_IsRebuilt_OtherLotsKept()
    {
        var (lotId, _) = await SeedStateAsync();
        await AddExtraSlotToSeedAsync(markLotEdited: false);
        await using (var db = NewContext())
        {
            db.ParkingLots.Add(ParkingLot.Create("bai-khac", "Bãi khác", "1 Đường A"));
            await db.SaveChangesAsync();
            await ParkingDataSeeder.SeedAsync(db);
        }

        var (lotIdAfter, slots) = await SeedStateAsync();
        lotIdAfter.Should().NotBe(lotId, "the outdated seed lot was rebuilt");
        slots.Should().Be(ParkingDataSeeder.SeedSlotCount);

        await using var check = NewContext();
        (await check.ParkingLots.AnyAsync(l => l.Code == "bai-khac")).Should().BeTrue();
    }

    [Fact]
    public async Task SeedLotB_HasEvChargingAmenity_PricingPolicy_And10EvSlots()
    {
        await using var db = NewContext();
        var outdoorLot = await db.ParkingLots.SingleOrDefaultAsync(l => l.Code == "lot-outdoor");
        outdoorLot.Should().NotBeNull();
        outdoorLot!.Amenities.HasFlag(LotAmenities.EvCharging).Should().BeTrue("Bãi B có 10 ô sạc EV nên tiện ích phải có EvCharging");

        var pricingPolicy = await db.LotPricingPolicies.FirstOrDefaultAsync(p => p.ParkingLotId == outdoorLot.Id);
        pricingPolicy.Should().NotBeNull("Bãi B phải có bảng giá mặc định");

        var evSlots = await db.ParkingSlots.Where(s => s.ParkingLotId == outdoorLot.Id && s.SlotType == SlotType.EV).ToListAsync();
        evSlots.Should().HaveCount(10, "Bãi B có đúng 10 ô sạc điện EV01-EV10");
        evSlots.Select(s => s.SlotCode).Should().BeEquivalentTo(Enumerable.Range(1, 10).Select(i => $"EV{i:D2}"));
    }

    [Fact]
    public async Task SeedLotD_HasEvChargingAmenity_PricingPolicy_And18EvSlots()
    {
        await using var db = NewContext();
        var diagonalLot = await db.ParkingLots.SingleOrDefaultAsync(l => l.Code == ParkingDataSeeder.DiagonalLotCode);
        diagonalLot.Should().NotBeNull();
        diagonalLot!.TotalCapacity.Should().Be(144);
        diagonalLot.Amenities.HasFlag(LotAmenities.EvCharging).Should().BeTrue("Bãi D có 18 ô sạc EV nên tiện ích phải có EvCharging");

        var pricingPolicy = await db.LotPricingPolicies.FirstOrDefaultAsync(p => p.ParkingLotId == diagonalLot.Id);
        pricingPolicy.Should().NotBeNull("Bãi D phải có bảng giá mặc định");

        var totalSlots = await db.ParkingSlots.CountAsync(s => s.ParkingLotId == diagonalLot.Id);
        totalSlots.Should().Be(144);

        var evSlots = await db.ParkingSlots.Where(s => s.ParkingLotId == diagonalLot.Id && s.SlotType == SlotType.EV).ToListAsync();
        evSlots.Should().HaveCount(18, "Bãi D có đúng 18 ô sạc điện EV01-EV18");
        evSlots.Select(s => s.SlotCode).Should().BeEquivalentTo(Enumerable.Range(1, 18).Select(i => $"EV{i:D2}"));
    }

    [Fact]
    public async Task DemoLotStaffSeeder_AssignsManagersAndStaffToAllFourLots()
    {
        var now = DateTimeOffset.UtcNow;
        await using (var db = NewContext())
        {
            var created = await DemoLotStaffSeeder.SeedAsync(db, now);
            created.Should().BeGreaterThan(0);
        }

        await using var check = NewContext();
        var lotsByCode = await check.ParkingLots.ToDictionaryAsync(l => l.Code);
        var activeStaffByLot = (await check.StaffAssignments.Where(a => a.IsActive).ToListAsync())
            .ToLookup(a => a.ParkingLotId, a => a.StaffUserId);

        lotsByCode[ParkingDataSeeder.SeedLotCode].ManagerId.Should().Be(DemoAccounts.MultiFloorManager.UserId);
        activeStaffByLot[lotsByCode[ParkingDataSeeder.SeedLotCode].Id].Should().Contain(DemoAccounts.MultiFloorStaff.UserId);

        lotsByCode[DemoLotStaffSeeder.OutdoorLotCode].ManagerId.Should().Be(DemoAccounts.OutdoorManager.UserId);
        activeStaffByLot[lotsByCode[DemoLotStaffSeeder.OutdoorLotCode].Id]
            .Should().Contain(DemoAccounts.OutdoorStaff.Select(s => s.UserId));

        lotsByCode[ParkingDataSeeder.UndergroundLotCode].ManagerId.Should().Be(DemoAccounts.Manager.UserId);
        activeStaffByLot[lotsByCode[ParkingDataSeeder.UndergroundLotCode].Id]
            .Should().Contain(DemoAccounts.Staff.Select(s => s.UserId));

        lotsByCode[ParkingDataSeeder.DiagonalLotCode].ManagerId.Should().Be(DemoAccounts.DiagonalManager.UserId);
        activeStaffByLot[lotsByCode[ParkingDataSeeder.DiagonalLotCode].Id].Should().Contain(DemoAccounts.DiagonalStaff.UserId);
    }
}
