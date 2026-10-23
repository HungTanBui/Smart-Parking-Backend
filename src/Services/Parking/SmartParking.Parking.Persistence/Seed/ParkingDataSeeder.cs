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
        var floorG = ParkingFloor.Create(lot.Id, 0, "Tầng G (Tầng trệt)", "G", "G", 0.0f, false);
        var floor1 = ParkingFloor.Create(lot.Id, 1, "Tầng 1 (Tầng F1)", "F1", "1", 3.8f, false);
        var floor2 = ParkingFloor.Create(lot.Id, 2, "Tầng 2 (Tầng F2)", "F2", "2", 7.6f, false);
        var floor3 = ParkingFloor.Create(lot.Id, 3, "Tầng 3 (Sân thượng)", "Rooftop", "3", 11.4f, true);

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
                var slotCode = $"{floor.SlotPrefix}-{zRamp.ZoneCode}{i:D2}";
                var isVip = (i <= 2);
                var status = GetSimulatedStatus(slotCode, out var plate);
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zRamp.Id, slotCode, i, x, 0.02f, 16.0f, MathF.PI, isVip ? SlotType.VIP : SlotType.Standard, false, status);
                if (status == SlotStatus.Occupied && plate != null) slot.MarkAsOccupied(plate);
                slots.Add(slot);
            }

            // 2. Zone West (West Row: x = -38.5)
            int numWestSlots = (floor.FloorNumber == 1 || floor.FloorNumber == 2) ? 7 : 8;
            for (int i = 1; i <= numWestSlots; i++)
            {
                float z = -9.6f + (i - 1) * 2.7f;
                var slotCode = $"{floor.SlotPrefix}-{zWest.ZoneCode}{i:D2}";
                var isHandicap = (i <= 2);
                var status = GetSimulatedStatus(slotCode, out var plate);
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zWest.Id, slotCode, i, -38.5f, 0.02f, z, MathF.PI / 2f, isHandicap ? SlotType.Handicap : SlotType.Standard, false, status);
                if (status == SlotStatus.Occupied && plate != null) slot.MarkAsOccupied(plate);
                slots.Add(slot);
            }

            // 3. Zone East (East Row: x = 38.5)
            // Tầng G, 1, 2 chỉ có đúng 7 ô (KHÔNG CÓ C08, I08, O08 vì cấn cửa Exit Check-out)
            int numEastSlots = floor.IsRooftop ? 8 : 7;
            for (int i = 1; i <= numEastSlots; i++)
            {
                float z = -12.4f + (i - 1) * 2.7f;
                var slotCode = $"{floor.SlotPrefix}-{zEast.ZoneCode}{i:D2}";
                var status = GetSimulatedStatus(slotCode, out var plate);
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zEast.Id, slotCode, i, 38.5f, 0.02f, z, -MathF.PI / 2f, SlotType.Standard, false, status);
                if (status == SlotStatus.Occupied && plate != null) slot.MarkAsOccupied(plate);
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
                var slotCode = $"{floor.SlotPrefix}-{zNorth.ZoneCode}{i:D2}";
                var isNearElevator = (x >= -20.0f && x <= -10.0f);
                var status = GetSimulatedStatus(slotCode, out var plate);
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zNorth.Id, slotCode, i, x, 0.02f, -17.8f, 0f, SlotType.Standard, isNearElevator, status);
                if (status == SlotStatus.Occupied && plate != null) slot.MarkAsOccupied(plate);
                slots.Add(slot);
            }

            // 5. Zone Center North (z = -2.8) - 5 bays x 4 slots = 20 slots
            for (int i = 1; i <= 20; i++)
            {
                float x = -24.0f + (i - 1) * 2.7f;
                var slotCode = $"{floor.SlotPrefix}-{zCenterNorth.ZoneCode}{i:D2}";
                var isVip = (i <= 2);
                var status = GetSimulatedStatus(slotCode, out var plate);
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zCenterNorth.Id, slotCode, i, x, 0.02f, -2.8f, MathF.PI, isVip ? SlotType.VIP : SlotType.Standard, false, status);
                if (status == SlotStatus.Occupied && plate != null) slot.MarkAsOccupied(plate);
                slots.Add(slot);
            }

            // 6. Zone Center South (z = +2.8) - 5 bays x 4 slots = 20 slots
            for (int i = 1; i <= 20; i++)
            {
                float x = -24.0f + (i - 1) * 2.7f;
                var slotCode = $"{floor.SlotPrefix}-{zCenterSouth.ZoneCode}{i:D2}";
                var status = GetSimulatedStatus(slotCode, out var plate);
                var slot = ParkingSlot.Create(lot.Id, floor.Id, zCenterSouth.Id, slotCode, i, x, 0.02f, 2.8f, 0f, SlotType.Standard, false, status);
                if (status == SlotStatus.Occupied && plate != null) slot.MarkAsOccupied(plate);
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
        var zoneA = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "A", "Khu A", "Zone A (Mái Che Tây Nam Ngoài)");
        var zoneB = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "B", "Khu B", "Zone B (Mái Che Tây Nam Trong)");
        var zoneC = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "C", "Khu C", "Zone C (Mái Che Đông Nam Trong)");
        var zoneD = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "D", "Khu D", "Zone D (Mái Che Đông Nam Ngoài)");
        var zoneG = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "G", "Khu G", "Zone G (Mái Che Đông Bắc Ngoài)");
        var zoneH = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "H", "Khu H", "Zone H (Mái Che Đông Bắc Trong)");
        var zoneI = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "I", "Khu I", "Zone I (Mái Che Tây Bắc Trong)");
        var zoneJ = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "J", "Khu J", "Zone J (Mái Che Tây Bắc Ngoài)");
        var zoneK = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "K", "Khu K", "Zone K (Dãy Viền Tây Bắc)");
        var zoneEV = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "EV", "Khu EV", "Khu Vực Xe Điện (EV Charging)");
        var zoneF = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "F", "Khu F", "Zone F (Dãy Viền Đông Bắc)");
        var zoneE = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "E", "Khu E", "Zone E (Dãy Viền Đông Nam)");
        var zoneL = ParkingZone.Create(outdoorLot.Id, outdoorFloor.Id, "L", "Khu L", "Zone L (Dãy Viền Bắc Trải Dài)");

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
                var statusW = GetSimulatedStatus(codeW, out var plateW);
                var slotWObj = ParkingSlot.Create(
                    outdoorLot.Id, outdoorFloor.Id, c.Zone.Id, codeW, slotIndex++,
                    c.X - 2.8f, 0.02f, z, -MathF.PI / 2, SlotType.Standard, false, statusW);
                if (statusW == SlotStatus.Occupied && plateW != null) slotWObj.MarkAsOccupied(plateW);
                outdoorSlots.Add(slotWObj);

                // East row (11..20)
                int colE = i + 11;
                var codeE = $"{c.Code}{colE:D2}";
                var statusE = GetSimulatedStatus(codeE, out var plateE);
                var slotEObj = ParkingSlot.Create(
                    outdoorLot.Id, outdoorFloor.Id, c.Zone.Id, codeE, slotIndex++,
                    c.X + 2.8f, 0.02f, z, MathF.PI / 2, SlotType.Standard, false, statusE);
                if (statusE == SlotStatus.Occupied && plateE != null) slotEObj.MarkAsOccupied(plateE);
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
            var status = GetSimulatedStatus(code, out var plate);
            var type = col <= 2 ? SlotType.Handicap : SlotType.Standard;
            var s = ParkingSlot.Create(outdoorLot.Id, outdoorFloor.Id, zoneK.Id, code, slotIndex++, -44.5f, 0.02f, z, MathF.PI / 2, type, false, status);
            if (status == SlotStatus.Occupied && plate != null) s.MarkAsOccupied(plate);
            outdoorSlots.Add(s);
        }

        // West South: Zone EV (EV01..EV10)
        for (int i = 0; i < 10; i++)
        {
            int col = i + 1;
            float z = startZSouth + i * slotW;
            var code = $"EV{col:D2}";
            var status = GetSimulatedStatus(code, out var plate);
            var s = ParkingSlot.Create(outdoorLot.Id, outdoorFloor.Id, zoneEV.Id, code, slotIndex++, -44.5f, 0.02f, z, MathF.PI / 2, SlotType.EV, false, status);
            if (status == SlotStatus.Occupied && plate != null) s.MarkAsOccupied(plate);
            outdoorSlots.Add(s);
        }

        // East North: Zone F (F01..F10)
        for (int i = 0; i < 10; i++)
        {
            int col = i + 1;
            float z = startZNorth + i * slotW;
            var code = $"F{col:D2}";
            var status = GetSimulatedStatus(code, out var plate);
            var s = ParkingSlot.Create(outdoorLot.Id, outdoorFloor.Id, zoneF.Id, code, slotIndex++, 44.5f, 0.02f, z, -MathF.PI / 2, SlotType.Standard, false, status);
            if (status == SlotStatus.Occupied && plate != null) s.MarkAsOccupied(plate);
            outdoorSlots.Add(s);
        }

        // East South: Zone E (E01..E10)
        for (int i = 0; i < 10; i++)
        {
            int col = i + 1;
            float z = startZSouth + i * slotW;
            var code = $"E{col:D2}";
            var status = GetSimulatedStatus(code, out var plate);
            var type = col <= 2 ? SlotType.VIP : SlotType.Standard;
            var s = ParkingSlot.Create(outdoorLot.Id, outdoorFloor.Id, zoneE.Id, code, slotIndex++, 44.5f, 0.02f, z, -MathF.PI / 2, type, false, status);
            if (status == SlotStatus.Occupied && plate != null) s.MarkAsOccupied(plate);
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
            var status = GetSimulatedStatus(code, out var plate);
            var type = (col <= 2 || col >= numNorth - 1) ? SlotType.Handicap : (col >= 15 && col <= 18 ? SlotType.VIP : SlotType.Standard);
            var s = ParkingSlot.Create(outdoorLot.Id, outdoorFloor.Id, zoneL.Id, code, slotIndex++, x, 0.02f, -48.4f, 0f, type, false, status);
            if (status == SlotStatus.Occupied && plate != null) s.MarkAsOccupied(plate);
            outdoorSlots.Add(s);
        }

        await context.ParkingSlots.AddRangeAsync(outdoorSlots);
        outdoorLot.UpdateCapacity(outdoorSlots.Count);
        await context.SaveChangesAsync();
    }
}

    private static SlotStatus GetSimulatedStatus(string slotCode, out string? plate)
    {
        // Ô 1-J02 luôn là Available theo yêu cầu người dùng
        if (slotCode.EndsWith("J02"))
        {
            plate = null;
            return SlotStatus.Available;
        }

        var hash = Math.Abs(slotCode.GetHashCode()) % 100;
        if (hash < 50)
        {
            plate = $"30A-{(800 + hash):D3}.{(hash * 7) % 99:D2}";
            return SlotStatus.Occupied;
        }
        if (hash < 75)
        {
            plate = null;
            return SlotStatus.Reserved;
        }
        if (hash < 80)
        {
            plate = null;
            return SlotStatus.Maintenance;
        }

        plate = null;
        return SlotStatus.Available;
    }
}
