using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.Entities;

public class ParkingSlot
{
    public Guid Id { get; private set; }
    public string SlotCode { get; private set; } = string.Empty;
    public Guid ParkingLotId { get; private set; }
    public Guid FloorId { get; private set; }
    public Guid ZoneId { get; private set; }
    public int SlotNumber { get; private set; }

    public SlotStatus Status { get; private set; } = SlotStatus.Available;
    public SlotType SlotType { get; private set; } = SlotType.Standard;
    public bool IsNearElevator { get; private set; }

    // 3D Engine Coordinates & Orientation
    public float PositionX { get; private set; }
    public float PositionY { get; private set; }
    public float PositionZ { get; private set; }
    public float RotationY { get; private set; }

    // Dynamic State
    public string? CurrentPlateNumber { get; private set; }
    public Guid? ReservedByUserId { get; private set; }
    public DateTime? ReservedUntil { get; private set; }
    public DateTime LastStatusChangedAt { get; private set; } = DateTime.UtcNow;

    // Soft delete: a deleted slot keeps its code and status history but is hidden everywhere
    public bool IsActive { get; private set; } = true;
    public DateTime? DeletedAt { get; private set; }
    public Guid? DeletedBy { get; private set; }

    // Optimistic Concurrency Control
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    public ParkingLot ParkingLot { get; private set; } = null!;
    public ParkingFloor Floor { get; private set; } = null!;
    public ParkingZone Zone { get; private set; } = null!;
    public ICollection<SlotStatusHistory> StatusHistories { get; private set; } = new List<SlotStatusHistory>();

    private ParkingSlot() { }

    public static ParkingSlot Create(
        Guid parkingLotId,
        Guid floorId,
        Guid zoneId,
        string slotCode,
        int slotNumber,
        float x,
        float y,
        float z,
        float rotationY,
        SlotType slotType = SlotType.Standard,
        bool isNearElevator = false,
        SlotStatus status = SlotStatus.Available)
    {
        return new ParkingSlot
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            FloorId = floorId,
            ZoneId = zoneId,
            SlotCode = slotCode.Trim().ToUpperInvariant(),
            SlotNumber = slotNumber,
            PositionX = x,
            PositionY = y,
            PositionZ = z,
            RotationY = rotationY,
            SlotType = slotType,
            IsNearElevator = isNearElevator,
            Status = status,
            LastStatusChangedAt = DateTime.UtcNow
        };
    }

    public void UpdateStatus(SlotStatus newStatus, string? plateNumber = null, Guid? reservedBy = null, DateTime? reservedUntil = null)
    {
        Status = newStatus;
        CurrentPlateNumber = plateNumber?.Trim();
        ReservedByUserId = reservedBy;
        ReservedUntil = reservedUntil;
        LastStatusChangedAt = DateTime.UtcNow;
    }

    public void MarkAsOccupied(string plateNumber)
    {
        Status = SlotStatus.Occupied;
        CurrentPlateNumber = plateNumber.Trim();
        LastStatusChangedAt = DateTime.UtcNow;
    }

    public void MarkAsReserved(Guid userId, string? plateNumber, DateTime reservedUntil)
    {
        Status = SlotStatus.Reserved;
        ReservedByUserId = userId;
        CurrentPlateNumber = plateNumber?.Trim();
        ReservedUntil = reservedUntil;
        LastStatusChangedAt = DateTime.UtcNow;
    }

    public void MarkAsAvailable()
    {
        Status = SlotStatus.Available;
        CurrentPlateNumber = null;
        ReservedByUserId = null;
        ReservedUntil = null;
        LastStatusChangedAt = DateTime.UtcNow;
    }

    /// <summary>Occupied or Reserved slots cannot be deleted (OR-LOT-03).</summary>
    public bool IsInUse => Status is SlotStatus.Occupied or SlotStatus.Reserved;

    /// <summary>Admin edit of the slot layout; null coordinates keep the current values.</summary>
    public void UpdateLayout(SlotType slotType, bool isNearElevator, float? x, float? y, float? z, float? rotationY)
    {
        SlotType = slotType;
        IsNearElevator = isNearElevator;
        PositionX = x ?? PositionX;
        PositionY = y ?? PositionY;
        PositionZ = z ?? PositionZ;
        RotationY = rotationY ?? RotationY;
    }

    public void Delete(Guid deletedBy)
    {
        IsActive = false;
        DeletedAt = DateTime.UtcNow;
        DeletedBy = deletedBy;
    }

    /// <summary>
    /// Status as seen by drivers and maps: a free slot on a floor under maintenance cannot be used, so it is reported
    /// as Maintenance. Parked and reserved slots keep their status until the car leaves.
    /// </summary>
    public static SlotStatus EffectiveStatus(SlotStatus status, FloorStatus floorStatus) =>
        floorStatus == FloorStatus.Maintenance && status == SlotStatus.Available ? SlotStatus.Maintenance : status;

    /// <summary><see cref="EffectiveStatus(SlotStatus, FloorStatus)"/> using the loaded floor (raw status when it is not loaded).</summary>
    public SlotStatus GetEffectiveStatus() => EffectiveStatus(Status, Floor?.Status ?? FloorStatus.Open);

    public void MarkAsMaintenance()
    {
        Status = SlotStatus.Maintenance;
        CurrentPlateNumber = null;
        ReservedByUserId = null;
        ReservedUntil = null;
        LastStatusChangedAt = DateTime.UtcNow;
    }
}
