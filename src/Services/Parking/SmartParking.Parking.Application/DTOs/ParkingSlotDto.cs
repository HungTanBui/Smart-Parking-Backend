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
    // Plate of the car on the slot: only lot staff, the lot owner and admins get it; everyone else (and every
    // SignalR payload, whose groups anyone can join) gets null, which is left out of the JSON
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CurrentPlateNumber,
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
    float Height = 5.0f,
    Guid ParkingLotId = default,
    bool IsPenaltyZone = false,
    bool IsPenaltySlot = false
)
{
    /// <summary>
    /// Slot as the maps see it: <c>Status</c> is the effective status (a free slot on a floor under maintenance is
    /// Maintenance), so load the slot with its floor. The plate number is left out (public view).
    /// </summary>
    /// <param name="s">The slot.</param>
    /// <returns>The public slot DTO.</returns>
    public static ParkingSlotDto From(ParkingSlot s) => From(s, includePlate: false);

    /// <summary>
    /// Same as <see cref="From(ParkingSlot)"/>; <paramref name="includePlate"/> is true only after the caller was
    /// checked to be staff on duty at the slot's lot, the lot owner, or an admin.
    /// </summary>
    /// <param name="s">The slot.</param>
    /// <param name="includePlate">Whether the caller may see the plate number.</param>
    /// <returns>The slot DTO.</returns>
    public static ParkingSlotDto From(ParkingSlot s, bool includePlate) => new(
        s.Id,
        s.SlotCode,
        s.FloorId,
        s.ZoneId,
        s.Zone?.ZoneCode ?? string.Empty,
        s.Zone?.ZoneName ?? string.Empty,
        s.SlotNumber,
        s.GetEffectiveStatus(),
        s.SlotType.Normalize(),
        s.IsNearElevator,
        s.PositionX,
        s.PositionY,
        s.PositionZ,
        s.RotationY,
        includePlate ? s.CurrentPlateNumber : null,
        s.ReservedByUserId,
        s.ReservedUntil,
        s.LastStatusChangedAt,
        s.PendingStatus,
        s.Row,
        s.Col,
        s.Orientation,
        s.Width,
        s.Height,
        s.ParkingLotId,
        s.IsEffectivePenaltySlot,
        s.IsPenaltySlot);
}

/// <summary>
/// Body of PATCH /slots/{slotCode}/status. Who reserved the slot and until when are not taken from the client (they
/// were spoofable); a manual Reserved has no owner and no end, and the change is audited under the caller's id.
/// </summary>
public record UpdateSlotStatusRequest(
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    SlotStatus Status,
    string? PlateNumber = null,
    string? Reason = null
);
