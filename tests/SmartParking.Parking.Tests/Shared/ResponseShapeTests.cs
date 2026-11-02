using System.Text.Json;
using SmartParking.Parking.Application.DTOs;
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
}
