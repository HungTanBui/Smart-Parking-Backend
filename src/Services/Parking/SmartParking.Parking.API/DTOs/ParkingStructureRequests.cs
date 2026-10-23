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

/// <summary>Response of a floor status change: the floor and the cars still parked / reserved on it.</summary>
public sealed record FloorStatusChangeResponse(FloorDto Floor, int OccupiedCount, int ReservedCount);

/// <summary>POST /api/v1/parking-lots/{lotId}/floors/{floorId}/zones.</summary>
public class CreateZoneRequest
{
    /// <summary>1–5 upper-case letters/digits, unique in the lot; cannot be changed later.</summary>
    public string? ZoneCode { get; init; }
    public string? ZoneName { get; init; }
    public string? Description { get; init; }
}

/// <summary>PUT /api/v1/parking-lots/{lotId}/zones/{zoneId}.</summary>
public class UpdateZoneRequest
{
    public string? ZoneName { get; init; }
    public string? Description { get; init; }
}

/// <summary>POST /api/v1/parking-lots/{lotId}/zones/{zoneId}/slots/bulk.</summary>
public class BulkCreateSlotsRequest
{
    /// <summary>1–200.</summary>
    public int Count { get; init; }

    /// <summary>Optional (1–999); by default numbering continues after the highest number used in the zone.</summary>
    public int? StartNumber { get; init; }

    /// <summary>Standard (default), VIP, Handicap, EV or SubscriptionOnly.</summary>
    public string? SlotType { get; init; }
}

/// <summary>PUT /api/v1/parking-lots/{lotId}/slots/{slotId}. Null coordinates keep the current values.</summary>
public class UpdateSlotRequest
{
    public string? SlotType { get; init; }
    public bool IsNearElevator { get; init; }
    public float? PositionX { get; init; }
    public float? PositionY { get; init; }
    public float? PositionZ { get; init; }
    public float? RotationY { get; init; }
}
