namespace SmartParking.Parking.API.DTOs;

/// <summary>Editable lot fields (POST and PUT). Opening hours are local "HH:mm".</summary>
public class ParkingLotFieldsRequest
{
    public string? Name { get; init; }
    public string? Address { get; init; }
    public string? Description { get; init; }
    public decimal? Latitude { get; init; }
    public decimal? Longitude { get; init; }
    public decimal? EntranceLatitude { get; init; }
    public decimal? EntranceLongitude { get; init; }
    public bool Is24Hours { get; init; } = true;
    public string? OpenTime { get; init; }
    public string? CloseTime { get; init; }
    public string? ContactPhone { get; init; }
    public decimal? HeightLimitMeters { get; init; }
    public bool IsCovered { get; init; }
    public List<string>? Amenities { get; init; }
    public int? SearchRadiusMeters { get; init; }
    public List<string>? SupportedVehicleTypes { get; init; }
}

/// <summary>
/// POST /api/v1/admin/parking-lots. <see cref="Code"/> is optional (generated from the name);
/// <see cref="ManagerId"/> (Identity user id of a Manager) can also be assigned later.
/// </summary>
public class CreateParkingLotRequest : ParkingLotFieldsRequest
{
    public string? Code { get; init; }
    public Guid? ManagerId { get; init; }
    /// <summary>Optional initial status ("Closed" or "Maintenance"; "Open" is rejected until penalty slots exist).</summary>
    public string? Status { get; init; }
}

/// <summary>PUT /api/v1/admin/parking-lots/{lotId}/manager: assign, change or remove (null) the lot's manager.</summary>
public class AssignLotManagerRequest
{
    public Guid? ManagerId { get; init; }
}

/// <summary>PUT /api/v1/manager/parking-lots/{lotId}: send every field (full update). The code cannot be changed.</summary>
public class UpdateParkingLotRequest : ParkingLotFieldsRequest
{
}

/// <summary>PATCH /api/v1/manager/parking-lots/{lotId}/status.</summary>
public class ChangeParkingLotStatusRequest
{
    /// <summary>"Open", "Closed" or "Maintenance".</summary>
    public string? Status { get; init; }

    public string? Reason { get; init; }
}
