using System.Text.Json;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using Xunit;

namespace SmartParking.Parking.Tests.Shared;

/// <summary>
/// Checks the serialized JSON (not a deserialized DTO, which would hide the field) of response DTOs whose
/// unused fields are hidden with [JsonIgnore]. Uses the same web defaults as MVC and SignalR.
/// </summary>
public class ResponseShapeTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    internal static JsonElement Serialize<T>(T value) => JsonSerializer.SerializeToElement(value, Web);

    internal static void AssertFields(JsonElement json, string[] absent, string[]? present = null)
    {
        foreach (var name in absent)
            Assert.False(json.TryGetProperty(name, out _), $"'{name}' should not be serialized: {json}");
        foreach (var name in present ?? [])
            Assert.True(json.TryGetProperty(name, out _), $"'{name}' should be serialized: {json}");
    }

    [Fact]
    public void ParkingLotEta_keeps_only_travel_fields()
    {
        var json = Serialize(new ParkingLotEtaResponseDto
        {
            ParkingLotId = Guid.NewGuid(),
            ParkingLotName = "Lot",
            OriginCoordinates = new CoordinatesDto(10.7, 106.6),
            DestinationCoordinates = new CoordinatesDto(10.8, 106.7),
            Distance = new DistanceDto(5070, "5.1 km"),
            Duration = new DurationDto(609, "10 phút"),
            IsFallback = true
        });

        AssertFields(json,
            ["parkingLotId", "parkingLotName", "originCoordinates", "destinationCoordinates", "originAddress", "destinationAddress", "status", "calculatedAt"],
            ["distance", "duration", "durationInTraffic", "travelMode", "isFallback"]);
        Assert.Equal(5, json.EnumerateObject().Count());
    }

    [Fact]
    public void Floor_hides_lot_id_and_status_time_and_null_reason()
    {
        var floor = new FloorDto(Guid.NewGuid(), Guid.NewGuid(), 0, "Tầng trệt", "G", "G", 0, false, 1, 4, "Open", null, DateTime.UtcNow);

        AssertFields(Serialize(floor), ["parkingLotId", "statusChangedAt", "statusReason"], ["id", "floorNumber", "status", "slotCount"]);
        AssertFields(Serialize(floor with { Status = "Maintenance", StatusReason = "Sơn" }), ["parkingLotId"], ["statusReason"]);
    }

    [Fact]
    public void Zone_hides_lot_id_keeps_floor_id_and_slot_count()
    {
        var zone = new ZoneDto(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A", "Khu A", null, 0);

        AssertFields(Serialize(zone), ["parkingLotId"], ["id", "floorId", "zoneCode", "zoneName", "description", "slotCount"]);
    }

    [Fact]
    public void Slot_hides_who_reserved_it_and_keeps_what_navi_reads()
    {
        var slot = new ParkingSlotDto(Guid.NewGuid(), "G-A01", Guid.NewGuid(), Guid.NewGuid(), "A", "Khu A", 1,
            SlotStatus.Reserved, SlotType.Standard, false, 0, 0, 0, 0, null, Guid.NewGuid(), DateTime.UtcNow, DateTime.UtcNow);

        // Same System.Text.Json serializer as the SlotStatusChanged SignalR payload; no plate means no plate field (H3)
        AssertFields(Serialize(slot), ["reservedByUserId", "currentPlateNumber"],
            ["id", "slotCode", "slotNumber", "floorId", "zoneName", "status", "slotType", "isNearElevator", "reservedUntil", "parkingLotId"]);

        // Lot staff (plate included on purpose) still get it
        AssertFields(Serialize(slot with { CurrentPlateNumber = "51K-777.66" }), [], ["currentPlateNumber"]);
    }

    [Fact]
    public void Lot_never_shows_audit_ids_and_omits_price_distance_manager_only_while_null()
    {
        var lot = ParkingLot.Create("LOT-S", "Bãi", "Địa chỉ", 10);

        var plain = Serialize(ParkingLotDto.From(lot, null, includeAudit: true));
        AssertFields(plain, ["createdBy", "updatedBy", "hourlyPrice", "distanceMeters", "distanceText", "managerId"], ["createdAt", "updatedAt", "hasEvCharging"]);

        // Search results (API 06) and the admin list (API 10) keep the values clients read
        var searched = ParkingLotDto.From(lot, null, includeAudit: true, hourlyPrice: 10_000, distanceMeters: 500, distanceText: "500 m")
            with { ManagerId = Guid.NewGuid() };
        AssertFields(Serialize(searched), ["createdBy", "updatedBy"], ["hourlyPrice", "distanceMeters", "distanceText", "managerId"]);
    }

    [Fact]
    public void Dashboard_hides_only_lot_status_and_keeps_null_revenue()
    {
        var dashboard = new LotDashboardDto(Guid.NewGuid(), "Lot", "Open", "2026-10-20", "2026-10-27",
            new LotSlotStatsDto(1, 1, 0, 0, 0, 0, 0), 0, 0, null, 0, null, [], [], [], [], null, null, "note");

        // FE compares revenue / averageParkingMinutes / peakHour to null: they must stay as explicit nulls
        AssertFields(Serialize(dashboard), ["lotStatus"], ["lotId", "lotName", "revenue", "averageParkingMinutes", "peakHour", "revenueNote"]);
    }

    [Fact]
    public void FacilityInfo_hides_coordinates()
    {
        var info = new ParkingFacilityInfoDto(Guid.NewGuid(), "LOT", "Lot", "Addr", 1, 10, 5, 3, 1, 1, 50, 40, 3, [], 10.7769, 106.7009);

        AssertFields(Serialize(info), ["latitude", "longitude"], ["id", "totalCapacity", "availableSlots", "floors", "unavailableSlots"]);
    }
}
