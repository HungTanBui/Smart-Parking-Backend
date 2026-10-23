using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Application.DTOs;

public record ParkingSlotDto(
    Guid Id,
    string SlotCode,
    Guid FloorId,
    Guid ZoneId,
    string ZoneCode,
    string ZoneName,
    int SlotNumber,
    SlotStatus Status,
    SlotType SlotType,
    bool IsNearElevator,
    float PositionX,
    float PositionY,
    float PositionZ,
    float RotationY,
    string? CurrentPlateNumber,
    Guid? ReservedByUserId,
    DateTime? ReservedUntil,
    DateTime LastStatusChangedAt
)
{
    /// <summary>
    /// Slot as the maps see it: <c>Status</c> is the effective status (a free slot on a floor under maintenance is
    /// Maintenance), so load the slot with its floor.
    /// </summary>
    public static ParkingSlotDto From(ParkingSlot s) => new(
        s.Id,
        s.SlotCode,
        s.FloorId,
        s.ZoneId,
        s.Zone?.ZoneCode ?? string.Empty,
        s.Zone?.ZoneName ?? string.Empty,
        s.SlotNumber,
        s.GetEffectiveStatus(),
        s.SlotType,
        s.IsNearElevator,
        s.PositionX,
        s.PositionY,
        s.PositionZ,
        s.RotationY,
        s.CurrentPlateNumber,
        s.ReservedByUserId,
        s.ReservedUntil,
        s.LastStatusChangedAt);
}

public record UpdateSlotStatusRequest(
    SlotStatus Status,
    string? PlateNumber = null,
    Guid? ReservedByUserId = null,
    DateTime? ReservedUntil = null,
    string? Reason = null
);
