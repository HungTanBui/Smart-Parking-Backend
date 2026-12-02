using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.API.DTOs;

/// <summary>POST /api/v1/parking-lots/{lotId}/floors.</summary>
public class CreateFloorRequest
{
    /// <summary>0 = ground floor, negative = basement (-10..200), unique in the lot.</summary>
    public int? FloorNumber { get; init; }
    public string? Name { get; init; }
    public string? ShortName { get; init; }

    /// <summary>Slot code prefix ("G", "1", "B1"); defaults from the floor number; cannot be changed later.</summary>
    public string? SlotPrefix { get; init; }

    public float? Elevation { get; init; }
    public bool IsRooftop { get; init; }
}

/// <summary>PUT /api/v1/parking-lots/{lotId}/floors/{floorId} (the slot prefix cannot change).</summary>
public class UpdateFloorRequest
{
    public int? FloorNumber { get; init; }
    public string? Name { get; init; }
    public string? ShortName { get; init; }
    public float? Elevation { get; init; }
    public bool IsRooftop { get; init; }
}

/// <summary>PATCH /api/v1/parking-lots/{lotId}/floors/{floorId}/status.</summary>
public class ChangeFloorStatusRequest
{
    /// <summary>"Open" or "Maintenance".</summary>
    public string? Status { get; init; }

    public string? Reason { get; init; }
}

/// <summary>
/// Response of a floor status change (flat): the floor's new status and the cars still parked / reserved on it. The
/// rest of the floor is unchanged and available from GET floor.
/// </summary>
public sealed record FloorStatusChangeResponse(
    Guid FloorId,
    string Status,
    string? StatusReason,
    DateTime? StatusChangedAt,
    int OccupiedCount,
    int ReservedCount)
{
    public static FloorStatusChangeResponse From(FloorStatusChangeResult result) => new(
        result.Floor.Id,
        result.Floor.Status,
        result.Floor.StatusReason,
        result.Floor.StatusChangedAt,
        result.OccupiedCount,
        result.ReservedCount);
}

/// <summary>POST /api/v1/parking-lots/{lotId}/floors/{floorId}/zones.</summary>
public class CreateZoneRequest
{
    /// <summary>1–5 upper-case letters/digits, unique in the lot; cannot be changed later.</summary>
    public string? ZoneCode { get; init; }
    public string? ZoneName { get; init; }
    public string? Description { get; init; }
    /// <summary>True when this zone is reserved for relocated wrong-slot vehicles.</summary>
    public bool IsPenaltyZone { get; init; }
}

/// <summary>PUT /api/v1/parking-lots/{lotId}/zones/{zoneId}.</summary>
public class UpdateZoneRequest
{
    public string? ZoneName { get; init; }
    public string? Description { get; init; }
    /// <summary>Optional flag to toggle whether this zone is a penalty zone.</summary>
    public bool? IsPenaltyZone { get; init; }
}

/// <summary>POST /api/v1/parking-lots/{lotId}/zones/{zoneId}/slots/bulk.</summary>
public class BulkCreateSlotsRequest
{
    /// <summary>1–200.</summary>
    public int Count { get; init; }

    /// <summary>Optional (1–999); by default numbering continues after the highest number used in the zone.</summary>
    public int? StartNumber { get; init; }

    /// <summary>Standard (default) or EV.</summary>
    public string? SlotType { get; init; }
}

/// <summary>PUT /api/v1/parking-lots/{lotId}/slots/{slotId}. Null coordinates keep the current values.</summary>
public class UpdateSlotRequest
{
    public string? SlotType { get; init; }
    public bool IsNearElevator { get; init; }
    public int? Row { get; init; }
    public int? Col { get; init; }
    public string? Orientation { get; init; }
    public float? Width { get; init; }
    public float? Height { get; init; }
    public float? PositionX { get; init; }
    public float? PositionY { get; init; }
    public float? PositionZ { get; init; }
    public float? RotationY { get; init; }
    /// <summary>True when this slot is designated for relocated wrong-slot vehicles.</summary>
    public bool? IsPenaltySlot { get; init; }
}

/// <summary>PATCH /api/v1/parking-lots/{lotId}/slots/batch (OR-LOT-04, OR-LOT-05).</summary>
public class BatchUpdateSlotsRequest
{
    public List<Guid>? SlotIds { get; init; }
    public string? SlotType { get; init; }
    public string? Status { get; init; }
    public bool ApplySafetySwitch { get; init; } = true;
}

/// <summary>PUT|POST /api/v1/parking-lots/{lotId}/floors/{floorId}/layout.</summary>
public class SaveFloorLayoutRequest
{
    public List<FloorSlotLayoutItemRequest>? Slots { get; init; }
    public List<FloorSlotLayoutItemRequest>? Spots { get; init; }

    public IReadOnlyList<FloorSlotLayoutItemRequest>? EffectiveSlots => Slots ?? Spots;
}

public class FloorSlotLayoutItemRequest
{
    public Guid Id { get; init; }
    public string? SlotType { get; init; }
    public string? Type { get; init; }
    public bool? IsNearElevator { get; init; }
    public int? Row { get; init; }
    public int? Col { get; init; }
    public string? Orientation { get; init; }
    public float? Width { get; init; }
    public float? Height { get; init; }
    public float? PositionX { get; init; }
    public float? PositionY { get; init; }
    public float? PositionZ { get; init; }
    public float? RotationY { get; init; }

    public string? EffectiveSlotType => SlotType ?? Type;
}
