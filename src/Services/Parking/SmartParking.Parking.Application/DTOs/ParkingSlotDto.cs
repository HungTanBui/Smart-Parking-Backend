using System.Text.Json.Serialization;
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
    DateTime LastStatusChangedAt,
    SlotStatus? PendingStatus = null,
    int? Row = null,
    int? Col = null,
    string? Orientation = "vertical",
    float Width = 2.5f,
    float Height = 5.0f
)
{
    public static ParkingSlotDto From(ParkingSlot s) => new(
        s.Id,
        s.SlotCode,
        s.FloorId,
        s.ZoneId,
        s.Zone?.ZoneCode ?? string.Empty,
        s.Zone?.ZoneName ?? string.Empty,
        s.SlotNumber,
        s.Status,
        s.SlotType,
        s.IsNearElevator,
        s.PositionX,
        s.PositionY,
        s.PositionZ,
        s.RotationY,
        s.CurrentPlateNumber,
        s.ReservedByUserId,
        s.ReservedUntil,
        s.LastStatusChangedAt,
        s.PendingStatus,
        s.Row,
        s.Col,
        s.Orientation,
        s.Width,
        s.Height);
}

public record UpdateSlotStatusRequest(
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    SlotStatus Status,
    string? PlateNumber = null,
    Guid? ReservedByUserId = null,
    DateTime? ReservedUntil = null,
    string? Reason = null
);
