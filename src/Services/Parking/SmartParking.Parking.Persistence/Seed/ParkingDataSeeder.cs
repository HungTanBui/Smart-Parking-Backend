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
    public const decimal SeedLatitude = 10.774364m;
    public const decimal SeedLongitude = 106.703950m;

    public static async Task SeedAsync(ParkingDbContext context)
    {
        // Chỉ xét bãi seed: bãi do admin tạo không bao giờ bị xóa ở đây
        var seedLot = await context.ParkingLots.FirstOrDefaultAsync(l => l.Code == SeedLotCode);
        if (seedLot != null)
        {
            // Bãi seed đã được admin chỉnh sửa (thông tin, tầng, khu, ô) thì không bao giờ tạo lại
            if (seedLot.UpdatedAt != null)
            {
                return;
            }

            // Tính cả ô/khu/tầng đã xóa mềm
            var seedSlots = context.ParkingSlots.IgnoreQueryFilters().Where(s => s.ParkingLotId == seedLot.Id);

            // Seed còn đúng (không có ô cấn cửa G-C08 và đủ 401 ô) thì giữ nguyên
            if (!await seedSlots.AnyAsync(s => s.SlotCode == "G-C08") &&
                await seedSlots.CountAsync() == SeedSlotCount)
            {
                // DB tạo trước khi có cột tọa độ (mặc định 0): bổ sung để API ETA (US-3.3) tính được
                if (seedLot.Latitude == 0m && seedLot.Longitude == 0m)
                {
                    seedLot.UpdateCoordinates(SeedLatitude, SeedLongitude);
                    await context.SaveChangesAsync();
                }
                return;
            }

            // Seed cũ: dọn dữ liệu của riêng bãi seed rồi tạo lại
            context.SlotStatusHistories.RemoveRange(context.SlotStatusHistories.Where(h => seedSlots.Select(s => s.Id).Contains(h.SlotId)));
            context.ParkingSlots.RemoveRange(seedSlots);
            context.ParkingZones.RemoveRange(context.ParkingZones.IgnoreQueryFilters().Where(z => z.ParkingLotId == seedLot.Id));
            context.ParkingFloors.RemoveRange(context.ParkingFloors.IgnoreQueryFilters().Where(f => f.ParkingLotId == seedLot.Id));
            context.ParkingLots.Remove(seedLot);
            await context.SaveChangesAsync();
        }

        // 1. Tạo Bãi xe Nguyễn Huệ
        var lot = ParkingLot.Create(
            SeedLotCode,
            new ParkingLotDetails(
                Name: "Bãi xe Nguyễn Huệ",
                Address: "68A Đường Nguyễn Huệ, Phường Bến Nghé, Quận 1, TP. Hồ Chí Minh",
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
