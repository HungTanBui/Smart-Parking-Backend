using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Domain.Entities;

public class ParkingLot
{
    public const int DefaultSearchRadiusMeters = 1000;

    public Guid Id { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public string? Description { get; private set; }

    // Location (WGS84) and entrance for navigation (OR-LOT-01)
    public decimal Latitude { get; private set; }
    public decimal Longitude { get; private set; }
    public decimal? EntranceLatitude { get; private set; }
    public decimal? EntranceLongitude { get; private set; }

    // Operation: Open/Closed/Maintenance and soft deactivation (OR-LOT-08: never hard-deleted)
    public ParkingLotStatus Status { get; private set; } = ParkingLotStatus.Open;
    public string? StatusReason { get; private set; }
    public bool IsActive { get; private set; } = true;

    // Opening hours are local (Vietnam) wall-clock times, not UTC. Close < Open means overnight.
    public bool Is24Hours { get; private set; } = true;
    public TimeOnly? OpenTime { get; private set; }
    public TimeOnly? CloseTime { get; private set; }

    public string? ContactPhone { get; private set; }
    public decimal? HeightLimitMeters { get; private set; }
    public bool IsCovered { get; private set; }
    public LotAmenities Amenities { get; private set; } = LotAmenities.None;
    public int SearchRadiusMeters { get; private set; } = DefaultSearchRadiusMeters;
    public SupportedVehicleTypes SupportedVehicleTypes { get; private set; } = SupportedVehicleTypes.Car;

    public int TotalFloors { get; private set; }
    public int TotalCapacity { get; private set; }

    /// <summary>Manager (lot owner) who runs this lot; assigned by an admin. Null = not assigned yet.</summary>
    public Guid? ManagerId { get; private set; }

    // 3D model dimensions
    public float Width { get; private set; }
    public float Depth { get; private set; }
    public float FloorHeight { get; private set; }

    // Audit (SRS 3.7.2: record the admin and time of each change)
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public Guid? CreatedBy { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public Guid? UpdatedBy { get; private set; }

    public ICollection<ParkingFloor> Floors { get; private set; } = new List<ParkingFloor>();
    public ICollection<ParkingZone> Zones { get; private set; } = new List<ParkingZone>();
    public ICollection<ParkingSlot> Slots { get; private set; } = new List<ParkingSlot>();

    private ParkingLot() { }

    /// <summary>
    /// Creates a new <see cref="ParkingLot"/> instance with dimensions and initial operating status.
    /// </summary>
    /// <param name="code">Unique parking lot code.</param>
    /// <param name="name">Parking lot display name.</param>
    /// <param name="address">Parking lot street address.</param>
    /// <param name="totalFloors">Initial floor count.</param>
    /// <param name="width">3D model width in meters.</param>
    /// <param name="depth">3D model depth in meters.</param>
    /// <param name="floorHeight">3D model floor height in meters.</param>
    /// <param name="initialStatus">Initial operating status.</param>
    /// <returns>The created <see cref="ParkingLot"/>.</returns>
    public static ParkingLot Create(
        string code,
        string name,
        string address,
        int totalFloors = 4,
        float width = 86f,
        float depth = 42f,
        float floorHeight = 3.8f,
        ParkingLotStatus initialStatus = ParkingLotStatus.Open)
    {
        return new ParkingLot
        {
            Id = Guid.NewGuid(),
            Code = code.Trim(),
            Name = name.Trim(),
            Address = address.Trim(),
            Status = initialStatus,
            TotalFloors = totalFloors,
            Width = width,
            Depth = depth,
            FloorHeight = floorHeight,
            CreatedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Creates a lot (by an admin, or by the seeder when <paramref name="createdBy"/> is null), optionally
    /// already assigned to its manager.
    /// </summary>
    /// <param name="code">Unique parking lot code.</param>
    /// <param name="details">Validated lot metadata.</param>
    /// <param name="createdBy">Admin user identifier, or <c>null</c> for seeded lots.</param>
    /// <param name="totalFloors">Initial floor count.</param>
    /// <param name="width">3D model width in meters.</param>
    /// <param name="depth">3D model depth in meters.</param>
    /// <param name="floorHeight">3D model floor height in meters.</param>
    /// <param name="managerId">Optional assigned manager identifier.</param>
    /// <param name="initialStatus">Initial operating status.</param>
    /// <returns>The created <see cref="ParkingLot"/>.</returns>
    public static ParkingLot Create(
        string code,
        ParkingLotDetails details,
        Guid? createdBy,
        int totalFloors = 0,
        float width = 86f,
        float depth = 42f,
        float floorHeight = 3.8f,
        Guid? managerId = null,
        ParkingLotStatus initialStatus = ParkingLotStatus.Open)
    {
        var lot = Create(code, details.Name, details.Address, totalFloors, width, depth, floorHeight, initialStatus);
        lot.ApplyDetails(details);
        lot.CreatedBy = createdBy;
        lot.ManagerId = managerId;
        return lot;
    }

    public void UpdateCapacity(int capacity)
    {
        TotalCapacity = capacity;
    }

    /// <summary>
    /// Sets the coordinates without marking the lot as edited by an admin. Used by the seeder for databases
    /// created before the coordinate columns existed (they default to 0), so the ETA API (US-3.3) works.
    /// </summary>
    public void UpdateCoordinates(decimal latitude, decimal longitude)
    {
        Latitude = Math.Round(latitude, 6);
        Longitude = Math.Round(longitude, 6);
    }

    /// <summary>
    /// Updates the name of the seed lot without marking it as edited by an admin.
    /// </summary>
    public void UpdateName(string name)
    {
        Name = name.Trim();
    }

    /// <summary>
    /// Updates the address of the seed lot without marking it as edited by an admin.
    /// </summary>
    public void UpdateAddress(string address)
    {
        Address = address.Trim();
    }

    /// <summary>
    /// Updates amenities of the seed lot without marking it as edited by an admin.
    /// </summary>
    public void UpdateAmenities(LotAmenities amenities)
    {
        Amenities = amenities;
    }

    /// <summary>
    /// Records an admin change of floors / zones / slots: floor and slot totals are recomputed from the
    /// active ones. Also marks the lot as edited, so the seeder never rebuilds it.
    /// </summary>
    public void RecordStructureChange(int activeFloors, int activeSlots, Guid changedBy)
    {
        TotalFloors = activeFloors;
        TotalCapacity = activeSlots;
        Touch(changedBy);
    }

    /// <summary>Records that an admin opened a floor or put it under maintenance (audit; the seeder never rebuilds the lot).</summary>
    public void RecordFloorStatusChange(Guid changedBy)
    {
        Touch(changedBy);
    }

    /// <summary>Full update of the editable information. The code never changes.</summary>
    public void UpdateDetails(ParkingLotDetails details, Guid updatedBy)
    {
        ApplyDetails(details);
        Touch(updatedBy);
    }

    public void ChangeStatus(ParkingLotStatus status, string? reason, Guid changedBy)
    {
        Status = status;
        StatusReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Touch(changedBy);
    }

    /// <summary>Admin assigns the lot to a manager, changes the manager, or removes it (null).</summary>
    public void AssignManager(Guid? managerId, Guid changedBy)
    {
        ManagerId = managerId;
        Touch(changedBy);
    }

    public void Deactivate(Guid changedBy)
    {
        IsActive = false;
        Touch(changedBy);
    }

    public void Activate(Guid changedBy)
    {
        IsActive = true;
        Touch(changedBy);
    }

    private void ApplyDetails(ParkingLotDetails details)
    {
        Name = details.Name.Trim();
        Address = details.Address.Trim();
        Description = string.IsNullOrWhiteSpace(details.Description) ? null : details.Description.Trim();
        Latitude = Math.Round(details.Latitude, 6);
        Longitude = Math.Round(details.Longitude, 6);
        EntranceLatitude = details.EntranceLatitude.HasValue ? Math.Round(details.EntranceLatitude.Value, 6) : null;
        EntranceLongitude = details.EntranceLongitude.HasValue ? Math.Round(details.EntranceLongitude.Value, 6) : null;
        Is24Hours = details.Is24Hours;
        OpenTime = details.Is24Hours ? null : details.OpenTime;
        CloseTime = details.Is24Hours ? null : details.CloseTime;
        ContactPhone = string.IsNullOrWhiteSpace(details.ContactPhone) ? null : details.ContactPhone.Trim();
        HeightLimitMeters = details.HeightLimitMeters.HasValue ? Math.Round(details.HeightLimitMeters.Value, 2) : null;
        IsCovered = details.IsCovered;
        Amenities = details.Amenities;
        SearchRadiusMeters = details.SearchRadiusMeters;
        SupportedVehicleTypes = details.SupportedVehicleTypes;
    }

    private void Touch(Guid by)
    {
        UpdatedAt = DateTime.UtcNow;
        UpdatedBy = by;
    }
}
