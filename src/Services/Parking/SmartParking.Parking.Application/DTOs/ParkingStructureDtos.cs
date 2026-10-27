using System.Text.Json.Serialization;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Application.DTOs;

/// <summary>Floor returned by /api/v1/parking-lots/{lotId}/floors. <c>Status</c> is "Open" or "Maintenance".</summary>
public sealed record FloorDto(
    Guid Id,
    Guid ParkingLotId,
    int FloorNumber,
    string Name,
    string ShortName,
    string SlotPrefix,
    float Elevation,
    bool IsRooftop,
    int ZoneCount,
    int SlotCount,
    string Status,
    string? StatusReason,
    DateTime? StatusChangedAt)
{
    public static FloorDto From(ParkingFloor f, int zoneCount, int slotCount) => new(
        f.Id, f.ParkingLotId, f.FloorNumber, f.Name, f.ShortName, f.SlotPrefix, f.Elevation, f.IsRooftop, zoneCount, slotCount,
        f.Status.ToString(), f.StatusReason,
        f.StatusChangedAt.HasValue ? DateTime.SpecifyKind(f.StatusChangedAt.Value, DateTimeKind.Utc) : null);
}

/// <summary>
/// Result of a floor status change: the floor, the cars still parked / reserved on it (an admin warning), and the
/// slots whose status as seen by the maps changed (pushed to the realtime clients, not returned by the API).
/// </summary>
public sealed record FloorStatusChangeResult(
    FloorDto Floor,
    bool IsUnderMaintenance,
    int OccupiedCount,
    int ReservedCount,
    IReadOnlyList<ParkingSlotDto> ChangedSlots);

/// <summary>Zone returned by the zone endpoints.</summary>
public sealed record ZoneDto(
    Guid Id,
    Guid ParkingLotId,
    Guid FloorId,
    string ZoneCode,
    string ZoneName,
    string? Description,
    int SlotCount)
{
    public static ZoneDto From(ParkingZone z, int slotCount) => new(
        z.Id, z.ParkingLotId, z.FloorId, z.ZoneCode, z.ZoneName, z.Description, slotCount);
}

/// <summary>
/// Slot returned by the slot management endpoints. Enums are strings (the old /api/v1/slots API keeps numbers).
/// </summary>
public sealed record ManagedSlotDto(
    Guid Id,
    Guid ParkingLotId,
    Guid FloorId,
    Guid ZoneId,
    string ZoneCode,
    string SlotCode,
    int SlotNumber,
    string Status,
    string? PendingStatus,
    string SlotType,
    bool IsNearElevator,
    int? Row,
    int? Col,
    string? Orientation,
    float Width,
    float Height,
    float PositionX,
    float PositionY,
    float PositionZ,
    float RotationY,
    string? CurrentPlateNumber,
    DateTime LastStatusChangedAt)
{
    public static ManagedSlotDto From(ParkingSlot s, string zoneCode) => new(
        s.Id,
        s.ParkingLotId,
        s.FloorId,
        s.ZoneId,
        zoneCode,
        s.SlotCode,
        s.SlotNumber,
        s.Status.ToString(),
        s.PendingStatus?.ToString(),
        s.SlotType.ToString(),
        s.IsNearElevator,
        s.Row,
        s.Col,
        s.Orientation,
        s.Width,
        s.Height,
        s.PositionX,
        s.PositionY,
        s.PositionZ,
        s.RotationY,
        s.CurrentPlateNumber,
        DateTime.SpecifyKind(s.LastStatusChangedAt, DateTimeKind.Utc));
}

/// <summary>Result of a bulk slot creation: the new slots and the lot capacity afterwards.</summary>
public sealed record BulkCreateSlotsResult(IReadOnlyList<ManagedSlotDto> Slots, int TotalCapacity);

/// <summary>Result of a batch slot update (OR-LOT-04, OR-LOT-05).</summary>
public sealed record BatchUpdateSlotsResultDto(
    int UpdatedCount,
    int SafetySwitchArmedCount,
    IReadOnlyList<ManagedSlotDto> Slots,
    [property: JsonIgnore] IReadOnlyList<ParkingSlotDto> RawSlots);

/// <summary>Result of saving a floor's 2D/3D layout.</summary>
public sealed record SaveFloorLayoutResultDto(Guid FloorId, int SyncedSlotCount);
