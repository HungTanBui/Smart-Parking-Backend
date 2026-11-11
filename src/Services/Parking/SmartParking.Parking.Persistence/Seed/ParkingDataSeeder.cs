using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Infrastructure.Persistence.Seed;

public static class ParkingDataSeeder
{
    public const string SeedLotCode = "bai-xe-nguyen-hue";
    public const int SeedSlotCount = 401;
    public const decimal SeedLatitude = 10.7730m;
    public const decimal SeedLongitude = 106.6628m;

    public const string SeedLotAddress = "332 Tô Hiến Thành, Diên Hồng, Hồ Chí Minh 700000, Việt Nam";
    public const string OutdoorLotAddress = "550 Cách Mạng Tháng Tám, Nhiêu Lộc, Hồ Chí Minh, Việt Nam";
    public const decimal OutdoorLatitude = 10.7853m;
    public const decimal OutdoorLongitude = 106.6676m;

    public const string UndergroundLotCode = "lot-underground";
    public const int UndergroundSlotCount = 272;
    public const string UndergroundLotName = "Bãi xe ngầm C";
    public const string UndergroundLotAddress = "12 Lê Duẩn, Bến Nghé, Quận 1, TP. Hồ Chí Minh";
    public const decimal UndergroundLatitude = 10.7801m;
    public const decimal UndergroundLongitude = 106.6992m;

    public const string DiagonalLotCode = "lot-diagonal";
    public const int DiagonalSlotCount = 144;
    public const string DiagonalLotName = "Bãi xe ngoài trời D";
    public const string DiagonalLotAddress = "1 Võ Văn Ngân, Phường Linh Chiểu, TP. Thủ Đức, TP. Hồ Chí Minh";
    public const decimal DiagonalLatitude = 10.8505m;
    public const decimal DiagonalLongitude = 106.7717m;

    /// <summary>
    /// Seeds default parking lots, floors, zones, pricing policies, and slots if they do not exist.
    /// </summary>
    /// <param name="context">The database context used for entity persistence.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task SeedAsync(ParkingDbContext context)
    {
        // Chỉ xét bãi seed: bãi do admin tạo không bao giờ bị xóa ở đây
        var seedLot = await context.ParkingLots.FirstOrDefaultAsync(l => l.Code == SeedLotCode);
        if (seedLot != null)
        {
            // Bãi seed đã được admin chỉnh sửa (thông tin, tầng, khu, ô) thì không bao giờ tạo lại
            if (seedLot.UpdatedAt == null)
            {
                // Tính cả ô/khu/tầng đã xóa mềm
                var seedSlots = context.ParkingSlots.IgnoreQueryFilters().Where(s => s.ParkingLotId == seedLot.Id);

                // Seed còn đúng (không có ô cấn cửa G-C08 và đủ 401 ô) thì giữ nguyên
                if (!await seedSlots.AnyAsync(s => s.SlotCode == "G-C08") &&
                    await seedSlots.CountAsync() == SeedSlotCount)
                {
                    if (seedLot.Latitude != SeedLatitude || seedLot.Longitude != SeedLongitude)
                    {
                        seedLot.UpdateCoordinates(SeedLatitude, SeedLongitude);
                    }
                    if (seedLot.Name != "Bãi xe nhiều tầng A")
                    {
                        seedLot.UpdateName("Bãi xe nhiều tầng A");
                    }
                    if (seedLot.Address != SeedLotAddress)
                    {
                        seedLot.UpdateAddress(SeedLotAddress);
                    }
                    await context.SaveChangesAsync();
                }
                else
                {
                    // Seed cũ: dọn dữ liệu của riêng bãi seed rồi tạo lại
                    context.SlotStatusHistories.RemoveRange(context.SlotStatusHistories.Where(h => seedSlots.Select(s => s.Id).Contains(h.SlotId)));
                    context.ParkingSlots.RemoveRange(seedSlots);
                    context.ParkingZones.RemoveRange(context.ParkingZones.IgnoreQueryFilters().Where(z => z.ParkingLotId == seedLot.Id));
                    context.ParkingFloors.RemoveRange(context.ParkingFloors.IgnoreQueryFilters().Where(f => f.ParkingLotId == seedLot.Id));
                    context.ParkingLots.Remove(seedLot);
                    await context.SaveChangesAsync();
                }
            }
        }

        // Tự động dọn dẹp riêng bãi ngầm C nếu bãi bị thiếu slots (< 272 slots)
        var existingUnderground = await context.ParkingLots.FirstOrDefaultAsync(l => l.Code == UndergroundLotCode);
        if (existingUnderground != null)
        {
            if (existingUnderground.Amenities.HasFlag(LotAmenities.Security24h) || existingUnderground.Amenities.HasFlag(LotAmenities.Camera))
            {
                existingUnderground.UpdateAmenities(LotAmenities.EvCharging | LotAmenities.AccessibleSlots);
                await context.SaveChangesAsync();
            }
            var undergroundSlotCount = await context.ParkingSlots.CountAsync(s => s.ParkingLotId == existingUnderground.Id);
            if (undergroundSlotCount < UndergroundSlotCount)
            {
                var oldSlots = context.ParkingSlots.Where(s => s.ParkingLotId == existingUnderground.Id);
                context.SlotStatusHistories.RemoveRange(context.SlotStatusHistories.Where(h => oldSlots.Any(s => s.Id == h.SlotId)));
                context.ParkingSlots.RemoveRange(oldSlots);
                context.ParkingZones.RemoveRange(context.ParkingZones.Where(z => z.ParkingLotId == existingUnderground.Id));
                context.ParkingFloors.RemoveRange(context.ParkingFloors.Where(f => f.ParkingLotId == existingUnderground.Id));
                context.ParkingLots.Remove(existingUnderground);
                await context.SaveChangesAsync();
            }
        }

        // Tự động dọn dẹp riêng bãi ngoài trời B nếu bãi bị thiếu slots (< 232 slots) hoặc còn dùng mã có dấu gạch ngang A-01
        var existingOutdoor = await context.ParkingLots.FirstOrDefaultAsync(l => l.Code == "lot-outdoor");
        if (existingOutdoor != null)
        {
            if (existingOutdoor.Address != OutdoorLotAddress)
            {
                existingOutdoor.UpdateAddress(OutdoorLotAddress);
                existingOutdoor.UpdateCoordinates(OutdoorLatitude, OutdoorLongitude);
                await context.SaveChangesAsync();
            }

            if (existingOutdoor.Amenities == LotAmenities.None)
            {
                existingOutdoor.UpdateAmenities(LotAmenities.EvCharging);
                await context.SaveChangesAsync();
            }

            if (!await context.LotPricingPolicies.AnyAsync(p => p.ParkingLotId == existingOutdoor.Id))
            {
                await context.LotPricingPolicies.AddAsync(LotPricingPolicy.CreateDefault(existingOutdoor.Id, existingOutdoor.CreatedAt, createdBy: null));
                await context.SaveChangesAsync();
            }

            var outdoorSlotCount = await context.ParkingSlots.CountAsync(s => s.ParkingLotId == existingOutdoor.Id);
            bool hasHyphenSlots = await context.ParkingSlots.AnyAsync(s => s.ParkingLotId == existingOutdoor.Id && s.SlotCode == "A-01");
            if (outdoorSlotCount < 232 || hasHyphenSlots)
            {
                var oldSlots = context.ParkingSlots.Where(s => s.ParkingLotId == existingOutdoor.Id);
                context.SlotStatusHistories.RemoveRange(context.SlotStatusHistories.Where(h => oldSlots.Any(s => s.Id == h.SlotId)));
                context.ParkingSlots.RemoveRange(oldSlots);
                context.ParkingZones.RemoveRange(context.ParkingZones.Where(z => z.ParkingLotId == existingOutdoor.Id));
                context.ParkingFloors.RemoveRange(context.ParkingFloors.Where(f => f.ParkingLotId == existingOutdoor.Id));
                context.ParkingLots.Remove(existingOutdoor);
                await context.SaveChangesAsync();
            }
        }

        // Tự động dọn dẹp riêng bãi ngoài trời D nếu bãi bị thiếu slots (< 144 slots)
        var existingDiagonal = await context.ParkingLots.FirstOrDefaultAsync(l => l.Code == DiagonalLotCode);
        if (existingDiagonal != null)
        {
            if (existingDiagonal.Address != DiagonalLotAddress)
            {
                existingDiagonal.UpdateAddress(DiagonalLotAddress);
                existingDiagonal.UpdateCoordinates(DiagonalLatitude, DiagonalLongitude);
                await context.SaveChangesAsync();
            }

            if (!await context.LotPricingPolicies.AnyAsync(p => p.ParkingLotId == existingDiagonal.Id))
            {
                await context.LotPricingPolicies.AddAsync(LotPricingPolicy.CreateDefault(existingDiagonal.Id, existingDiagonal.CreatedAt, createdBy: null));
                await context.SaveChangesAsync();
            }

            var existingZones = await context.ParkingZones.Where(z => z.ParkingLotId == existingDiagonal.Id).ToListAsync();
            foreach (var z in existingZones)
            {
                if (z.ZoneCode == "A") z.Update("Zone A", "Zone A");
                else if (z.ZoneCode == "B") z.Update("Zone B", "Zone B");
                else if (z.ZoneCode == "C") z.Update("Zone C", "Zone C");
                else if (z.ZoneCode == "D") z.Update("Zone D", "Zone D");
                else if (z.ZoneCode == "EV") z.Update("Zone EV", "Zone EV");
            }
            await context.SaveChangesAsync();

            var diagonalSlotCount = await context.ParkingSlots.CountAsync(s => s.ParkingLotId == existingDiagonal.Id);
            if (diagonalSlotCount < DiagonalSlotCount)
            {
                var oldSlots = context.ParkingSlots.Where(s => s.ParkingLotId == existingDiagonal.Id);
                context.SlotStatusHistories.RemoveRange(context.SlotStatusHistories.Where(h => oldSlots.Any(s => s.Id == h.SlotId)));
                context.ParkingSlots.RemoveRange(oldSlots);
                context.ParkingZones.RemoveRange(context.ParkingZones.Where(z => z.ParkingLotId == existingDiagonal.Id));
                context.ParkingFloors.RemoveRange(context.ParkingFloors.Where(f => f.ParkingLotId == existingDiagonal.Id));
                context.ParkingLots.Remove(existingDiagonal);
                await context.SaveChangesAsync();
            }
        }

        // 1. Tạo Bãi xe nhiều tầng A nếu chưa có
        if (!await context.ParkingLots.AnyAsync(l => l.Code == SeedLotCode))
        {
        var lot = ParkingLot.Create(
            SeedLotCode,
            new ParkingLotDetails(
                Name: "Bãi xe nhiều tầng A",
                Address: SeedLotAddress,
                Description: "Bãi đỗ ô tô nhiều tầng (tầng G, tầng 1, tầng 2 và sân thượng).",
                Latitude: SeedLatitude,
                Longitude: SeedLongitude,
                EntranceLatitude: null,
                EntranceLongitude: null,
                Is24Hours: true,
                OpenTime: null,
                CloseTime: null,
                ContactPhone: null,
                HeightLimitMeters: 2.2m,
                IsCovered: true,
                Amenities: LotAmenities.AccessibleSlots | LotAmenities.Security24h | LotAmenities.Camera,
                SearchRadiusMeters: ParkingLot.DefaultSearchRadiusMeters,
                SupportedVehicleTypes: SupportedVehicleTypes.Car),
            createdBy: null,
            totalFloors: 4,
            width: 86f,
            depth: 42f,
            floorHeight: 3.8f);
        lot.UpdateCapacity(SeedSlotCount);

        await context.ParkingLots.AddAsync(lot);
        // Bảng giá mặc định theo SRS 3.5.1 (phiên bản 1)
        await context.LotPricingPolicies.AddAsync(LotPricingPolicy.CreateDefault(lot.Id, lot.CreatedAt, createdBy: null));
        await context.SaveChangesAsync();

        // 2. Tạo 4 Tầng
        var floorG = ParkingFloor.Create(lot.Id, 0, "Tầng G", "G", "", 0.0f, false);
        var floor1 = ParkingFloor.Create(lot.Id, 1, "Tầng 1", "F1", "", 3.8f, false);
        var floor2 = ParkingFloor.Create(lot.Id, 2, "Tầng 2", "F2", "", 7.6f, false);
        var floor3 = ParkingFloor.Create(lot.Id, 3, "Tầng 3", "Rooftop", "", 11.4f, true);

        var floors = new[] { floorG, floor1, floor2, floor3 };
        await context.ParkingFloors.AddRangeAsync(floors);
        await context.SaveChangesAsync();

        // 3. Tạo 24 Zones nối tiếp A -> X (chỉ ghi tên khu)
        var zones = new List<ParkingZone>
        {
            // Tầng G (A -> F)
            ParkingZone.Create(lot.Id, floorG.Id, "A", "Khu A", "Dãy tường phía Nam dọc theo ram dốc tầng G"),
            ParkingZone.Create(lot.Id, floorG.Id, "B", "Khu B", "Dãy tường bên trái tầng G"),
            ParkingZone.Create(lot.Id, floorG.Id, "C", "Khu C", "Dãy tường bên phải gần thang thoát hiểm tầng G"),
            ParkingZone.Create(lot.Id, floorG.Id, "D", "Khu D", "Dãy tường phía sau gần thang máy tầng G"),
            ParkingZone.Create(lot.Id, floorG.Id, "E", "Khu E", "Cụm đôi trung tâm hướng Bắc tầng G"),
            ParkingZone.Create(lot.Id, floorG.Id, "F", "Khu F", "Cụm đôi trung tâm hướng Nam tầng G"),

            // Tầng 1 (G -> L)
            ParkingZone.Create(lot.Id, floor1.Id, "G", "Khu G", "Dãy tường phía Nam dọc theo ram dốc tầng 1"),
            ParkingZone.Create(lot.Id, floor1.Id, "H", "Khu H", "Dãy tường bên trái tầng 1"),
            ParkingZone.Create(lot.Id, floor1.Id, "I", "Khu I", "Dãy tường bên phải gần thang thoát hiểm tầng 1"),
            ParkingZone.Create(lot.Id, floor1.Id, "J", "Khu J", "Dãy tường phía sau gần thang máy tầng 1"),
            ParkingZone.Create(lot.Id, floor1.Id, "K", "Khu K", "Cụm đôi trung tâm hướng Bắc tầng 1"),
            ParkingZone.Create(lot.Id, floor1.Id, "L", "Khu L", "Cụm đôi trung tâm hướng Nam tầng 1"),

            // Tầng 2 (M -> R)
            ParkingZone.Create(lot.Id, floor2.Id, "M", "Khu M", "Dãy tường phía Nam dọc theo ram dốc tầng 2"),
            ParkingZone.Create(lot.Id, floor2.Id, "N", "Khu N", "Dãy tường bên trái tầng 2"),
            ParkingZone.Create(lot.Id, floor2.Id, "O", "Khu O", "Dãy tường bên phải gần thang thoát hiểm tầng 2"),
            ParkingZone.Create(lot.Id, floor2.Id, "P", "Khu P", "Dãy tường phía sau gần thang máy tầng 2"),
            ParkingZone.Create(lot.Id, floor2.Id, "Q", "Khu Q", "Cụm đôi trung tâm hướng Bắc tầng 2"),
            ParkingZone.Create(lot.Id, floor2.Id, "R", "Khu R", "Cụm đôi trung tâm hướng Nam tầng 2"),

            // Tầng 3 (S -> X)
            ParkingZone.Create(lot.Id, floor3.Id, "S", "Khu S", "Dãy tường phía Nam ngoài trời tầng mái"),
            ParkingZone.Create(lot.Id, floor3.Id, "T", "Khu T", "Dãy phía Tây ngoài trời tầng mái"),
            ParkingZone.Create(lot.Id, floor3.Id, "U", "Khu U", "Dãy phía Đông ngoài trời tầng mái"),
            ParkingZone.Create(lot.Id, floor3.Id, "V", "Khu V", "Dãy phía Bắc ngoài trời tầng mái"),
            ParkingZone.Create(lot.Id, floor3.Id, "W", "Khu W", "Cụm đôi trung tâm hướng Bắc tầng mái"),
            ParkingZone.Create(lot.Id, floor3.Id, "X", "Khu X", "Cụm đôi trung tâm hướng Nam tầng mái")
        };

        await context.ParkingZones.AddRangeAsync(zones);
        await context.SaveChangesAsync();

        // 4. Sinh chính xác 401 ô đỗ khớp 100% bản vẽ kiến trúc 3D
        var zoneMap = zones.ToDictionary(z => z.ZoneCode);
        var slots = new List<ParkingSlot>();

        foreach (var floor in floors)
        {
            var (zRamp, zWest, zEast, zNorth, zCenterNorth, zCenterSouth) = floor.FloorNumber switch
            {
                0 => (zoneMap["A"], zoneMap["B"], zoneMap["C"], zoneMap["D"], zoneMap["E"], zoneMap["F"]),
                1 => (zoneMap["G"], zoneMap["H"], zoneMap["I"], zoneMap["J"], zoneMap["K"], zoneMap["L"]),
                2 => (zoneMap["M"], zoneMap["N"], zoneMap["O"], zoneMap["P"], zoneMap["Q"], zoneMap["R"]),
                _ => (zoneMap["S"], zoneMap["T"], zoneMap["U"], zoneMap["V"], zoneMap["W"], zoneMap["X"])
            };

            // 1. Zone Ramp (South Row: z = 16.0)
            int numRampSlots = floor.FloorNumber switch
            {
                0 => 23,
                1 => 22,
                2 => 22,
                _ => 24
            };
            for (int i = 1; i <= numRampSlots; i++)
            {
                float x = -30.0f + (i - 1) * 2.7f;
                var slotCode = $"{zRamp.ZoneCode}{i:D2}";
                var isVip = (i <= 2);
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zRamp.Id, slotCode, i, x, 0.02f, 16.0f, MathF.PI, isVip ? SlotType.VIP : SlotType.Standard, false, SlotStatus.Available);
                slots.Add(slot);
            }

            // 2. Zone West (West Row: x = -38.5)
            int numWestSlots = (floor.FloorNumber == 1 || floor.FloorNumber == 2) ? 7 : 8;
            for (int i = 1; i <= numWestSlots; i++)
            {
                float z = -9.6f + (i - 1) * 2.7f;
                var slotCode = $"{zWest.ZoneCode}{i:D2}";
                var isHandicap = (i <= 2);
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zWest.Id, slotCode, i, -38.5f, 0.02f, z, MathF.PI / 2f, isHandicap ? SlotType.Handicap : SlotType.Standard, false, SlotStatus.Available);
                slots.Add(slot);
            }

            // 3. Zone East (East Row: x = 38.5)
            // Tầng G, 1, 2 chỉ có đúng 7 ô (KHÔNG CÓ C08, I08, O08 vì cấn cửa Exit Check-out)
            int numEastSlots = floor.IsRooftop ? 8 : 7;
            for (int i = 1; i <= numEastSlots; i++)
            {
                float z = -12.4f + (i - 1) * 2.7f;
                var slotCode = $"{zEast.ZoneCode}{i:D2}";
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zEast.Id, slotCode, i, 38.5f, 0.02f, z, -MathF.PI / 2f, SlotType.Standard, false, SlotStatus.Available);
                slots.Add(slot);
            }

            // 4. Zone North (North Row: z = -17.8)
            int numNorthSlots = floor.FloorNumber switch
            {
                0 => 23,
                1 => 22,
                2 => 22,
                _ => 24
            };
            for (int i = 1; i <= numNorthSlots; i++)
            {
                float x = -35.0f + (i - 1) * 2.7f;
                var slotCode = $"{zNorth.ZoneCode}{i:D2}";
                var isNearElevator = (x >= -20.0f && x <= -10.0f);
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zNorth.Id, slotCode, i, x, 0.02f, -17.8f, 0f, SlotType.Standard, isNearElevator, SlotStatus.Available);
                slots.Add(slot);
            }

            // 5. Zone Center North (z = -2.8) - 5 bays x 4 slots = 20 slots
            for (int i = 1; i <= 20; i++)
            {
                float x = -24.0f + (i - 1) * 2.7f;
                var slotCode = $"{zCenterNorth.ZoneCode}{i:D2}";
                var isVip = (i <= 2);
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zCenterNorth.Id, slotCode, i, x, 0.02f, -2.8f, MathF.PI, isVip ? SlotType.VIP : SlotType.Standard, false, SlotStatus.Available);
                slots.Add(slot);
            }

            // 6. Zone Center South (z = +2.8) - 5 bays x 4 slots = 20 slots
            for (int i = 1; i <= 20; i++)
            {
                float x = -24.0f + (i - 1) * 2.7f;
                var slotCode = $"{zCenterSouth.ZoneCode}{i:D2}";
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zCenterSouth.Id, slotCode, i, x, 0.02f, 2.8f, 0f, SlotType.Standard, false, SlotStatus.Available);
                slots.Add(slot);
            }
        }

        await context.ParkingSlots.AddRangeAsync(slots);
        lot.UpdateCapacity(slots.Count);
        await context.SaveChangesAsync();
    }

    // 2. Tạo Bãi xe ngoài trời B nếu chưa có
    if (!await context.ParkingLots.AnyAsync(l => l.Code == "lot-outdoor"))
    {
        var outdoorLot = ParkingLot.Create(
            "lot-outdoor",
            new ParkingLotDetails(
                Name: "Bãi xe ngoài trời B",
                Address: OutdoorLotAddress,
                Description: "Bãi đỗ ô tô ngoài trời với các khu vực mái che solar và trạm sạc xe điện.",
                Latitude: OutdoorLatitude,
                Longitude: OutdoorLongitude,
                EntranceLatitude: null,
                EntranceLongitude: null,
                Is24Hours: true,
                OpenTime: null,
                CloseTime: null,
                ContactPhone: null,
                HeightLimitMeters: null,
                IsCovered: false,
                Amenities: LotAmenities.EvCharging,
                SearchRadiusMeters: ParkingLot.DefaultSearchRadiusMeters,
                SupportedVehicleTypes: SupportedVehicleTypes.Car),
            createdBy: null,
            totalFloors: 1,
            width: 100f,
            depth: 120f,
            floorHeight: 0f);
        outdoorLot.UpdateCapacity(232);

        await context.ParkingLots.AddAsync(outdoorLot);
        // Bảng giá mặc định theo SRS 3.5.1 (phiên bản 1)
        await context.LotPricingPolicies.AddAsync(LotPricingPolicy.CreateDefault(outdoorLot.Id, outdoorLot.CreatedAt, createdBy: null));
        await context.SaveChangesAsync();

        var outdoorFloor = ParkingFloor.Create(outdoorLot.Id, 0, "Ngoài trời", "OD", "OD", 0.0f, true);
        await context.ParkingFloors.AddAsync(outdoorFloor);
        await context.SaveChangesAsync();

        // 13 Zones
        var zoneA = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "A", "Khu A", "ngoài trời - zone A");
        var zoneB = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "B", "Khu B", "ngoài trời - zone B");
        var zoneC = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "C", "Khu C", "ngoài trời - zone C");
        var zoneD = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "D", "Khu D", "ngoài trời - zone D");
        var zoneG = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "G", "Khu G", "ngoài trời - zone G");
        var zoneH = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "H", "Khu H", "ngoài trời - zone H");
        var zoneI = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "I", "Khu I", "ngoài trời - zone I");
        var zoneJ = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "J", "Khu J", "ngoài trời - zone J");
        var zoneK = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "K", "Khu K", "ngoài trời - zone K");
        var zoneEV = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "EV", "Khu EV", "ngoài trời - zone EV");
        var zoneF = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "F", "Khu F", "ngoài trời - zone F");
        var zoneE = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "E", "Khu E", "ngoài trời - zone E");
        var zoneL = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "L", "Khu L", "ngoài trời - zone L");

        var outdoorZones = new[] { zoneA, zoneB, zoneC, zoneD, zoneG, zoneH, zoneI, zoneJ, zoneK, zoneEV, zoneF, zoneE, zoneL };
        await context.ParkingZones.AddRangeAsync(outdoorZones);
        await context.SaveChangesAsync();

        var outdoorSlots = new List<ParkingSlot>();
        int slotIndex = 1;
        const float slotW = 2.6f;

        // 1. 8 Canopies (A, B, C, D, G, H, I, J)
        var canopies = new[]
        {
            new { Zone = zoneA, Code = "A", X = -28.8f, Z = 22.5f },
            new { Zone = zoneB, Code = "B", X = -9.6f,  Z = 22.5f },
            new { Zone = zoneC, Code = "C", X = 9.6f,   Z = 22.5f },
            new { Zone = zoneD, Code = "D", X = 28.8f,  Z = 22.5f },
            new { Zone = zoneG, Code = "G", X = 28.8f,  Z = -22.5f },
            new { Zone = zoneH, Code = "H", X = 9.6f,   Z = -22.5f },
            new { Zone = zoneI, Code = "I", X = -9.6f,  Z = -22.5f },
            new { Zone = zoneJ, Code = "J", X = -28.8f, Z = -22.5f },
        };

        foreach (var c in canopies)
        {
            float startZ = c.Z - ((10 - 1) * slotW) / 2f;
            for (int i = 0; i < 10; i++)
            {
                int colW = i + 1;
                float z = startZ + i * slotW;

                // West row (01..10)
                var codeW = $"{c.Code}{colW:D2}";
                var slotWObj = ParkingSlot.Create(
                    outdoorLot.Id, outdoorFloor.Id, c.Zone.Id, codeW, slotIndex++,
                    c.X - 2.8f, 0.02f, z, -MathF.PI / 2, SlotType.Standard, false, SlotStatus.Available);
                outdoorSlots.Add(slotWObj);

                // East row (11..20)
                int colE = i + 11;
                var codeE = $"{c.Code}{colE:D2}";
                var slotEObj = ParkingSlot.Create(
                    outdoorLot.Id, outdoorFloor.Id, c.Zone.Id, codeE, slotIndex++,
                    c.X + 2.8f, 0.02f, z, MathF.PI / 2, SlotType.Standard, false, SlotStatus.Available);
                outdoorSlots.Add(slotEObj);
            }
        }

        // 2. Uncovered Perimeter Rows (West: K, EV; East: F, E)
        float startZNorth = -22.5f - ((10 - 1) * slotW) / 2f;
        float startZSouth = 22.5f - ((10 - 1) * slotW) / 2f;

        // West North: Zone K (K01..K10)
        for (int i = 0; i < 10; i++)
        {
            int col = i + 1;
            float z = startZNorth + i * slotW;
            var code = $"K{col:D2}";
            var type = col <= 2 ? SlotType.Handicap : SlotType.Standard;
            var s = ParkingSlot.Create(outdoorLot.Id, outdoorFloor.Id, zoneK.Id, code, slotIndex++, -44.5f, 0.02f, z, MathF.PI / 2, type, false, SlotStatus.Available);
            outdoorSlots.Add(s);
        }

        // West South: Zone EV (EV01..EV10)
        for (int i = 0; i < 10; i++)
        {
            int col = i + 1;
            float z = startZSouth + i * slotW;
            var code = $"EV{col:D2}";
            var s = ParkingSlot.Create(outdoorLot.Id, outdoorFloor.Id, zoneEV.Id, code, slotIndex++, -44.5f, 0.02f, z, MathF.PI / 2, SlotType.EV, false, SlotStatus.Available);
            outdoorSlots.Add(s);
        }

        // East North: Zone F (F01..F10)
        for (int i = 0; i < 10; i++)
        {
            int col = i + 1;
            float z = startZNorth + i * slotW;
            var code = $"F{col:D2}";
            var s = ParkingSlot.Create(outdoorLot.Id, outdoorFloor.Id, zoneF.Id, code, slotIndex++, 44.5f, 0.02f, z, -MathF.PI / 2, SlotType.Standard, false, SlotStatus.Available);
            outdoorSlots.Add(s);
        }

        // East South: Zone E (E01..E10)
        for (int i = 0; i < 10; i++)
        {
            int col = i + 1;
            float z = startZSouth + i * slotW;
            var code = $"E{col:D2}";
            var type = col <= 2 ? SlotType.VIP : SlotType.Standard;
            var s = ParkingSlot.Create(outdoorLot.Id, outdoorFloor.Id, zoneE.Id, code, slotIndex++, 44.5f, 0.02f, z, -MathF.PI / 2, type, false, SlotStatus.Available);
            outdoorSlots.Add(s);
        }

        // 3. North Continuous Row: Zone L (32 slots)
        const int numNorth = 32;
        float startXNorth = -((numNorth - 1) * slotW) / 2f;
        for (int i = 0; i < numNorth; i++)
        {
            int col = i + 1;
            float x = startXNorth + i * slotW;
            var code = $"L{col:D2}";
            var type = (col <= 2 || col >= numNorth - 1) ? SlotType.Handicap : (col >= 15 && col <= 18 ? SlotType.VIP : SlotType.Standard);
            var s = ParkingSlot.Create(outdoorLot.Id, outdoorFloor.Id, zoneL.Id, code, slotIndex++, x, 0.02f, -48.4f, 0f, type, false, SlotStatus.Available);
            outdoorSlots.Add(s);
        }

        await context.ParkingSlots.AddRangeAsync(outdoorSlots);
        outdoorLot.UpdateCapacity(outdoorSlots.Count);
        await context.SaveChangesAsync();
    }

        // 3. Tạo Bãi xe ngầm C nếu chưa có
        await SeedUndergroundLotAsync(context);

        // 4. Tạo Bãi xe ngoài trời D nếu chưa có
        await SeedDiagonalLotAsync(context);
    }

    /// <summary>
    /// Seeds the third parking facility (SPACEIN Tower Underground Parking B1/B2) with its pricing policy, floors, zones, and 272 slots.
    /// </summary>
    /// <param name="context">The database context used for entity persistence.</param>
    /// <returns>A task representing the asynchronous seeding operation.</returns>
    private static async Task SeedUndergroundLotAsync(ParkingDbContext context)
    {
        if (await context.ParkingLots.AnyAsync(l => l.Code == UndergroundLotCode))
        {
            return;
        }

        var undergroundLot = ParkingLot.Create(
            UndergroundLotCode,
            new ParkingLotDetails(
                Name: UndergroundLotName,
                Address: UndergroundLotAddress,
                Description: "Bãi đỗ xe ngầm 2 tầng hiện đại tại tòa nhà SPACEIN Tower, tích hợp hệ thống trạm sạc xe điện EV cao cấp và kiểm soát an ninh tự động.",
                Latitude: UndergroundLatitude,
                Longitude: UndergroundLongitude,
                EntranceLatitude: null,
                EntranceLongitude: null,
                Is24Hours: true,
                OpenTime: null,
                CloseTime: null,
                ContactPhone: null,
                HeightLimitMeters: 2.2m,
                IsCovered: true,
                Amenities: LotAmenities.EvCharging | LotAmenities.AccessibleSlots,
                SearchRadiusMeters: ParkingLot.DefaultSearchRadiusMeters,
                SupportedVehicleTypes: SupportedVehicleTypes.Car),
            createdBy: null,
            totalFloors: 2,
            width: 88f,
            depth: 49.2f,
            floorHeight: 3.6f);
        undergroundLot.UpdateCapacity(UndergroundSlotCount);

        await context.ParkingLots.AddAsync(undergroundLot);
        // Bảng giá mặc định theo SRS 3.5.1
        await context.LotPricingPolicies.AddAsync(LotPricingPolicy.CreateDefault(undergroundLot.Id, undergroundLot.CreatedAt, createdBy: null));
        await context.SaveChangesAsync();

        var floorB1 = ParkingFloor.Create(undergroundLot.Id, 0, "Tầng hầm B1", "B1", "B1", -3.6f, false);
        var floorB2 = ParkingFloor.Create(undergroundLot.Id, 1, "Tầng hầm B2", "B2", "B2", -7.2f, false);
        await context.ParkingFloors.AddRangeAsync(floorB1, floorB2);
        await context.SaveChangesAsync();

        // 16 Zones: 8 on B1 (A..H), 8 on B2 (I..P)
        var zoneA = ParkingZone.Create(undergroundLot.Id, floorB1.Id, "A", "Khu A", "Tầng hầm B1 - Sát tường Bắc");
        var zoneB = ParkingZone.Create(undergroundLot.Id, floorB1.Id, "B", "Khu B", "Tầng hầm B1 - Giữa phía Bắc");
        var zoneC = ParkingZone.Create(undergroundLot.Id, floorB1.Id, "C", "Khu C", "Tầng hầm B1 - Giữa phía Nam");
        var zoneD = ParkingZone.Create(undergroundLot.Id, floorB1.Id, "D", "Khu D", "Tầng hầm B1 - Cạnh ramp (Bắc)");
        var zoneE = ParkingZone.Create(undergroundLot.Id, floorB1.Id, "E", "Khu E", "Tầng hầm B1 - Cạnh ramp (Nam)");
        var zoneF = ParkingZone.Create(undergroundLot.Id, floorB1.Id, "F", "Khu F", "Tầng hầm B1 - Sát tường Nam");
        var zoneG = ParkingZone.Create(undergroundLot.Id, floorB1.Id, "G", "Khu G", "Tầng hầm B1 - Trạm sạc EV phía Tây");
        var zoneH = ParkingZone.Create(undergroundLot.Id, floorB1.Id, "H", "Khu H", "Tầng hầm B1 - Trạm sạc EV phía Đông");

        var zoneI = ParkingZone.Create(undergroundLot.Id, floorB2.Id, "I", "Khu I", "Tầng hầm B2 - Sát tường Bắc");
        var zoneJ = ParkingZone.Create(undergroundLot.Id, floorB2.Id, "J", "Khu J", "Tầng hầm B2 - Giữa phía Bắc");
        var zoneK = ParkingZone.Create(undergroundLot.Id, floorB2.Id, "K", "Khu K", "Tầng hầm B2 - Giữa phía Nam");
        var zoneL = ParkingZone.Create(undergroundLot.Id, floorB2.Id, "L", "Khu L", "Tầng hầm B2 - Cạnh ramp (Bắc)");
        var zoneM = ParkingZone.Create(undergroundLot.Id, floorB2.Id, "M", "Khu M", "Tầng hầm B2 - Cạnh ramp (Nam)");
        var zoneN = ParkingZone.Create(undergroundLot.Id, floorB2.Id, "N", "Khu N", "Tầng hầm B2 - Sát tường Nam");
        var zoneO = ParkingZone.Create(undergroundLot.Id, floorB2.Id, "O", "Khu O", "Tầng hầm B2 - Trạm sạc EV phía Tây");
        var zoneP = ParkingZone.Create(undergroundLot.Id, floorB2.Id, "P", "Khu P", "Tầng hầm B2 - Trạm sạc EV phía Đông");

        var allZones = new[] { zoneA, zoneB, zoneC, zoneD, zoneE, zoneF, zoneG, zoneH, zoneI, zoneJ, zoneK, zoneL, zoneM, zoneN, zoneO, zoneP };
        await context.ParkingZones.AddRangeAsync(allZones);
        await context.SaveChangesAsync();

        var slots = new List<ParkingSlot>();
        int globalSlotIndex = 1;
        const float stallW = 2.7f;
        const float halfStall = stallW / 2f - 0.01f;

        var rowsDef = new[]
        {
            new { Axis = 'x', FixedCoord = -27.4f, RotY = 0f,           Start = -31.05f, Count = 23, RowCode = "A" },
            new { Axis = 'x', FixedCoord = -16.2f, RotY = MathF.PI,     Start = -31.05f, Count = 23, RowCode = "B" },
            new { Axis = 'x', FixedCoord = -11.0f, RotY = 0f,           Start = -31.05f, Count = 23, RowCode = "C" },
            new { Axis = 'x', FixedCoord = 0.2f,   RotY = MathF.PI,     Start = -31.05f, Count = 12, RowCode = "D" },
            new { Axis = 'x', FixedCoord = 5.4f,   RotY = 0f,           Start = -31.05f, Count = 12, RowCode = "E" },
            new { Axis = 'x', FixedCoord = 16.6f,  RotY = MathF.PI,     Start = -31.05f, Count = 23, RowCode = "F" },
            new { Axis = 'z', FixedCoord = -41.4f, RotY = MathF.PI / 2f, Start = -24.3f,  Count = 14, RowCode = "G" },
            new { Axis = 'z', FixedCoord = 41.4f,  RotY = -MathF.PI / 2f, Start = -24.3f, Count = 14, RowCode = "H" }
        };

        var floors = new[]
        {
            new { Floor = floorB1, Zones = new[] { zoneA, zoneB, zoneC, zoneD, zoneE, zoneF, zoneG, zoneH }, FloorIndex = 0 },
            new { Floor = floorB2, Zones = new[] { zoneI, zoneJ, zoneK, zoneL, zoneM, zoneN, zoneO, zoneP }, FloorIndex = 1 }
        };

        foreach (var fl in floors)
        {
            for (int r = 0; r < rowsDef.Length; r++)
            {
                var rowDef = rowsDef[r];
                var targetZone = fl.Zones[r];
                int col = 1;

                for (int k = 0; k < rowDef.Count; k++)
                {
                    float along = rowDef.Start + stallW * (k + 0.5f);
                    float x = rowDef.Axis == 'x' ? along : rowDef.FixedCoord;
                    float z = rowDef.Axis == 'x' ? rowDef.FixedCoord : along;

                    bool blocked = false;
                    if (rowDef.RowCode == "A" && (x + halfStall > -4.05f && x - halfStall < 4.05f))
                    {
                        blocked = true;
                    }
                    if (rowDef.RowCode == "F" && fl.FloorIndex == 0)
                    {
                        if (MathF.Abs(x - (-24f)) < 3.2f + halfStall || MathF.Abs(x - 24f) < 3.2f + halfStall)
                        {
                            blocked = true;
                        }
                    }
                    if ((rowDef.RowCode == "G" || rowDef.RowCode == "H") && z > 11f)
                    {
                        blocked = true;
                    }

                    if (blocked) continue;

                    var slotCode = $"{targetZone.ZoneCode}{col:D2}";
                    bool isEV = rowDef.RowCode == "G" || rowDef.RowCode == "H";
                    SlotType slotType = SlotType.Standard;
                    bool isNearElevator = false;

                    if (isEV)
                    {
                        slotType = SlotType.EV;
                    }
                    else if (rowDef.RowCode == "A")
                    {
                        isNearElevator = (x >= -7.0f && x <= 7.0f);
                        if (col <= 2) slotType = SlotType.Handicap;
                    }
                    else if (rowDef.RowCode == "B" && col <= 2)
                    {
                        slotType = SlotType.VIP;
                    }

                    var slot = ParkingSlot.Create(
                        undergroundLot.Id,
                        fl.Floor.Id,
                        targetZone.Id,
                        slotCode,
                        globalSlotIndex++,
                        x,
                        0.02f,
                        z,
                        rowDef.RotY,
                        slotType,
                        isNearElevator,
                        SlotStatus.Available,
                        row: r + 1,
                        col: col,
                        orientation: "vertical");

                    slots.Add(slot);
                    col++;
                }
            }
        }

        await context.ParkingSlots.AddRangeAsync(slots);
        undergroundLot.UpdateCapacity(slots.Count);
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Seeds the fourth parking facility (Bãi xe ngoài trời D) with its pricing policy, floor, zones, and 144 herringbone diagonal slots.
    /// </summary>
    /// <param name="context">The database context used for entity persistence.</param>
    /// <returns>A task representing the asynchronous seeding operation.</returns>
    private static async Task SeedDiagonalLotAsync(ParkingDbContext context)
    {
        if (await context.ParkingLots.AnyAsync(l => l.Code == DiagonalLotCode))
        {
            return;
        }

        var diagonalLot = ParkingLot.Create(
            DiagonalLotCode,
            new ParkingLotDetails(
                Name: DiagonalLotName,
                Address: DiagonalLotAddress,
                Description: "Bãi đỗ ô tô ngoài trời hiện đại, tích hợp trạm sạc nhanh xe điện EV và kiểm soát ra vào ANPR thông minh.",
                Latitude: DiagonalLatitude,
                Longitude: DiagonalLongitude,
                EntranceLatitude: null,
                EntranceLongitude: null,
                Is24Hours: true,
                OpenTime: null,
                CloseTime: null,
                ContactPhone: null,
                HeightLimitMeters: null,
                IsCovered: false,
                Amenities: LotAmenities.EvCharging | LotAmenities.AccessibleSlots,
                SearchRadiusMeters: ParkingLot.DefaultSearchRadiusMeters,
                SupportedVehicleTypes: SupportedVehicleTypes.Car),
            createdBy: null,
            totalFloors: 1,
            width: 116f,
            depth: 120f,
            floorHeight: 0f);
        diagonalLot.UpdateCapacity(DiagonalSlotCount);

        await context.ParkingLots.AddAsync(diagonalLot);
        // Bảng giá mặc định theo SRS 3.5.1
        await context.LotPricingPolicies.AddAsync(LotPricingPolicy.CreateDefault(diagonalLot.Id, diagonalLot.CreatedAt, createdBy: null));
        await context.SaveChangesAsync();

        var diagonalFloor = ParkingFloor.Create(diagonalLot.Id, 0, "Ngoài trời", "OD", "OD", 0.0f, true);
        await context.ParkingFloors.AddAsync(diagonalFloor);
        await context.SaveChangesAsync();

        // 5 Zones: D, C, B, A, EV (Clean "Zone X" naming without extra sub-labels)
        var zoneD = ParkingZone.Create(diagonalLot.Id, diagonalFloor.Id, "D", "Zone D", "Zone D");
        var zoneC = ParkingZone.Create(diagonalLot.Id, diagonalFloor.Id, "C", "Zone C", "Zone C");
        var zoneB = ParkingZone.Create(diagonalLot.Id, diagonalFloor.Id, "B", "Zone B", "Zone B");
        var zoneA = ParkingZone.Create(diagonalLot.Id, diagonalFloor.Id, "A", "Zone A", "Zone A");
        var zoneEV = ParkingZone.Create(diagonalLot.Id, diagonalFloor.Id, "EV", "Zone EV", "Zone EV");

        var zones = new[] { zoneD, zoneC, zoneB, zoneA, zoneEV };
        await context.ParkingZones.AddRangeAsync(zones);
        await context.SaveChangesAsync();

        var zoneMap = new Dictionary<string, ParkingZone>
        {
            ["D"] = zoneD,
            ["C"] = zoneC,
            ["B"] = zoneB,
            ["A"] = zoneA,
            ["EV"] = zoneEV
        };

        const float diagonalAngle = MathF.PI / 5.6f;
        float diagonalTan = MathF.Tan(diagonalAngle);

        float[] rowSpineSlotX =
        [
            -31.95f, -28.65f, -25.35f, -22.05f, -18.75f, -15.45f,
            -8.25f, -4.95f, -1.65f, 1.65f, 4.95f, 8.25f,
            15.45f, 18.75f, 22.05f, 25.35f, 28.65f, 31.95f
        ];

        var rowConfigs = new[]
        {
            new { Code = "D", SpineZ = -42.6f, CenterZ = -39.95f, OpenDirZ = 1, ColOffset = 0, Row = 1 },
            new { Code = "C", SpineZ = -25.4f, CenterZ = -28.05f, OpenDirZ = -1, ColOffset = 0, Row = 2 },
            new { Code = "C", SpineZ = -25.4f, CenterZ = -22.75f, OpenDirZ = 1, ColOffset = 18, Row = 3 },
            new { Code = "B", SpineZ = -8.4f, CenterZ = -11.05f, OpenDirZ = -1, ColOffset = 0, Row = 4 },
            new { Code = "B", SpineZ = -8.4f, CenterZ = -5.75f, OpenDirZ = 1, ColOffset = 18, Row = 5 },
            new { Code = "A", SpineZ = 8.6f, CenterZ = 5.95f, OpenDirZ = -1, ColOffset = 0, Row = 6 },
            new { Code = "A", SpineZ = 8.6f, CenterZ = 11.25f, OpenDirZ = 1, ColOffset = 18, Row = 7 },
            new { Code = "EV", SpineZ = 24.8f, CenterZ = 22.15f, OpenDirZ = -1, ColOffset = 0, Row = 8 }
        };

        var slots = new List<ParkingSlot>();
        int globalSlotIndex = 1;

        foreach (var r in rowConfigs)
        {
            var targetZone = zoneMap[r.Code];
            float dzFromSpine = r.CenterZ - r.SpineZ;
            float rotY = r.OpenDirZ < 0 ? (MathF.PI - diagonalAngle) : -diagonalAngle;

            for (int i = 0; i < rowSpineSlotX.Length; i++)
            {
                int colNum = r.ColOffset + i + 1;
                float spineX = rowSpineSlotX[i];
                float x = MathF.Round(spineX + dzFromSpine * (-1) * diagonalTan, 3);
                float z = r.CenterZ;
                string slotCode = $"{r.Code}{colNum:D2}";

                var slotType = SlotType.Standard;
                if (r.Code == "EV")
                {
                    slotType = SlotType.EV;
                }
                else if (r.Code == "A" && colNum <= 3)
                {
                    slotType = SlotType.VIP;
                }

                var slot = ParkingSlot.Create(
                    diagonalLot.Id,
                    diagonalFloor.Id,
                    targetZone.Id,
                    slotCode,
                    globalSlotIndex++,
                    x,
                    0.02f,
                    z,
                    rotY,
                    slotType,
                    false,
                    SlotStatus.Available,
                    row: r.Row,
                    col: colNum,
                    orientation: "diagonal");

                slots.Add(slot);
            }
        }

        await context.ParkingSlots.AddRangeAsync(slots);
        diagonalLot.UpdateCapacity(slots.Count);
        await context.SaveChangesAsync();
    }
}
