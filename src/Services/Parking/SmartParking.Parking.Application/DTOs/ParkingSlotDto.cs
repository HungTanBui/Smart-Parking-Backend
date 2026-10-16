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
);

public record UpdateSlotStatusRequest(
    SlotStatus Status,
    string? PlateNumber = null,
    Guid? ReservedByUserId = null,
    DateTime? ReservedUntil = null,
    string? Reason = null
);
