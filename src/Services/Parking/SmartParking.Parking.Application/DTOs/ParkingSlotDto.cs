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
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    SlotStatus Status,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    SlotType SlotType,
    bool IsNearElevator,
    float PositionX,
    float PositionY,
    float PositionZ,
    float RotationY,
    string? CurrentPlateNumber,
    // Who reserved the slot is personal data no client reads; kept for the handlers, not serialized (API or SignalR)
    [property: JsonIgnore] Guid? ReservedByUserId,
    DateTime? ReservedUntil,
    DateTime LastStatusChangedAt,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    SlotStatus? PendingStatus = null,
    int? Row = null,
    int? Col = null,
    string? Orientation = "vertical",
    float Width = 2.5f,
    float Height = 5.0f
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

/// <summary>
/// DTO chứa thông tin yêu cầu tạm giữ ô đỗ xe trong 15 phút (US-4.1 & US-4.2).
/// </summary>
/// <param name="PlateNumber">Biển số xe của người đặt (tùy chọn).</param>
public record HoldSlotRequest(string? PlateNumber = null);
