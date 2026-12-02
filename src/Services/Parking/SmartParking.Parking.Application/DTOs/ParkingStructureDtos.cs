using System.Text.Json.Serialization;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// Floor returned by /api/v1/parking-lots/{lotId}/floors. <c>Status</c> is "Open" or "Maintenance". The lot id (in the
/// path) and the status change time are not serialized: no client reads them; the status change response carries
/// the time.
/// </summary>
public sealed record FloorDto(
    Guid Id,
    [property: JsonIgnore] Guid ParkingLotId,
    int FloorNumber,
    string Name,
    string ShortName,
    string SlotPrefix,
    float Elevation,
    bool IsRooftop,
    int ZoneCount,
    int SlotCount,
    string Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StatusReason,
    [property: JsonIgnore] DateTime? StatusChangedAt)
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

/// <summary>Zone returned by the zone endpoints. The lot id is not serialized: the caller has it in the path.</summary>
public sealed record ZoneDto(
    Guid Id,
    [property: JsonIgnore] Guid ParkingLotId,
    Guid FloorId,
    string ZoneCode,
    string ZoneName,
    string? Description,
    int SlotCount,
    bool IsPenaltyZone = false)
{
    /// <summary>
    /// Maps a <see cref="ParkingZone"/> entity to a <see cref="ZoneDto"/>.
    /// </summary>
    /// <param name="z">The parking zone entity.</param>
    /// <param name="slotCount">Active slot count in the zone.</param>
    /// <returns>The mapped <see cref="ZoneDto"/>.</returns>
    public static ZoneDto From(ParkingZone z, int slotCount) => new(
        z.Id, z.ParkingLotId, z.FloorId, z.ZoneCode, z.ZoneName, z.Description, slotCount, z.IsPenaltyZone);
}

/// <summary>
/// Slot returned by the slot management endpoints. Enums are strings (the old /api/v1/slots API keeps numbers).
/// The 2D/3D layout (row, col, orientation, size, position, rotation) is not serialized: the layout editor reads and
/// saves it through the old slot API and the floor layout endpoint.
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
    [property: JsonIgnore] int? Row,
    [property: JsonIgnore] int? Col,
    [property: JsonIgnore] string? Orientation,
    [property: JsonIgnore] float Width,
    [property: JsonIgnore] float Height,
    [property: JsonIgnore] float PositionX,
    [property: JsonIgnore] float PositionY,
    [property: JsonIgnore] float PositionZ,
    [property: JsonIgnore] float RotationY,
    string? CurrentPlateNumber,
    DateTime LastStatusChangedAt,
    bool IsPenaltySlot = false)
{
    /// <summary>
    /// Creates a <see cref="ManagedSlotDto"/> from a domain <see cref="ParkingSlot"/> entity.
    /// </summary>
    /// <param name="s">The slot entity.</param>
    /// <param name="zoneCode">The parent zone code.</param>
    /// <returns>The mapped <see cref="ManagedSlotDto"/>.</returns>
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
        s.SlotType.Normalize().ToString(),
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
        DateTime.SpecifyKind(s.LastStatusChangedAt, DateTimeKind.Utc),
        s.IsPenaltySlot);
}

/// <summary>
/// Slot in a zone's slot list (GET zone slots): only what the structure tab shows. Lot, floor and zone come from
/// the path; layout and live occupancy (plate number) are not part of this view.
/// </summary>
public sealed record ZoneSlotDto(
    Guid Id,
    Guid ZoneId,
    string SlotCode,
    int SlotNumber,
    string Status,
    string SlotType,
    bool IsNearElevator)
{
    /// <summary>
    /// Creates a <see cref="ZoneSlotDto"/> from a domain <see cref="ParkingSlot"/> entity.
    /// </summary>
    /// <param name="s">The slot entity.</param>
    /// <returns>The mapped <see cref="ZoneSlotDto"/>.</returns>
    public static ZoneSlotDto From(ParkingSlot s) => new(
        s.Id, s.ZoneId, s.SlotCode, s.SlotNumber, s.Status.ToString(), s.SlotType.Normalize().ToString(), s.IsNearElevator);
}

/// <summary>Result of a bulk slot creation: the new slots and the lot capacity afterwards.</summary>
public sealed record BulkCreateSlotsResult(IReadOnlyList<ManagedSlotDto> Slots, int TotalCapacity);

/// <summary>Result of a batch slot update (OR-LOT-04, OR-LOT-05). The count is only used for the message.</summary>
public sealed record BatchUpdateSlotsResultDto(
    [property: JsonIgnore] int UpdatedCount,
    int SafetySwitchArmedCount,
    IReadOnlyList<ManagedSlotDto> Slots,
    [property: JsonIgnore] IReadOnlyList<ParkingSlotDto> RawSlots);

/// <summary>Result of saving a floor's 2D/3D layout. The floor id is not serialized: the caller has it in the path.</summary>
public sealed record SaveFloorLayoutResultDto([property: JsonIgnore] Guid FloorId, int SyncedSlotCount);
