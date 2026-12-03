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
    public SlotStatus? PendingStatus { get; private set; }
    public SlotType SlotType { get; private set; } = SlotType.Standard;
    public bool IsNearElevator { get; private set; }

    /// <summary>True when this individual slot is designated as a penalty slot for relocated wrong-slot vehicles.</summary>
    public bool IsPenaltySlot { get; private set; }

    /// <summary>True when either this slot itself or its parent zone is designated for penalty relocations.</summary>
    public bool IsEffectivePenaltySlot => IsPenaltySlot || (Zone?.IsPenaltyZone ?? false);

    // 2D Architectural Grid & Dimensions
    public int? Row { get; private set; }
    public int? Col { get; private set; }
    public string? Orientation { get; private set; } = "vertical";
    public float Width { get; private set; } = 2.5f;
    public float Height { get; private set; } = 5.0f;

    // 3D Engine Coordinates & Orientation
    public float PositionX { get; private set; }
    public float PositionY { get; private set; }
    public float PositionZ { get; private set; }
    public float RotationY { get; private set; }

    // Dynamic State
    public string? CurrentPlateNumber { get; private set; }
    public Guid? ReservedByUserId { get; private set; }

    /// <summary>Identifier of the reservation or monthly subscription currently holding this slot.</summary>
    public Guid? ReservedByReservationId { get; private set; }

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

    /// <summary>
    /// Creates a new <see cref="ParkingSlot"/> instance with normalized slot type and formatting.
    /// </summary>
    /// <param name="parkingLotId">Parent parking lot identifier.</param>
    /// <param name="floorId">Parent floor identifier.</param>
    /// <param name="zoneId">Parent zone identifier.</param>
    /// <param name="slotCode">Human-readable slot code.</param>
    /// <param name="slotNumber">Sequential slot number within the zone.</param>
    /// <param name="x">3D X coordinate.</param>
    /// <param name="y">3D Y coordinate.</param>
    /// <param name="z">3D Z coordinate.</param>
    /// <param name="rotationY">3D Y rotation in radians.</param>
    /// <param name="slotType">Parking slot type (normalized to Standard or EV).</param>
    /// <param name="isNearElevator">Whether the slot is located near an elevator.</param>
    /// <param name="status">Initial operational status.</param>
    /// <param name="row">Optional 2D grid row.</param>
    /// <param name="col">Optional 2D grid column.</param>
    /// <param name="orientation">2D orientation (vertical or horizontal).</param>
    /// <param name="width">2D/3D width in meters.</param>
    /// <param name="height">2D/3D length in meters.</param>
    /// <returns>The created <see cref="ParkingSlot"/>.</returns>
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
        SlotStatus status = SlotStatus.Available,
        int? row = null,
        int? col = null,
        string? orientation = "vertical",
        float width = 2.5f,
        float height = 5.0f)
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
            SlotType = slotType.Normalize(),
            IsNearElevator = isNearElevator,
            Status = status,
            Row = row,
            Col = col,
            Orientation = string.IsNullOrWhiteSpace(orientation) ? "vertical" : orientation.Trim().ToLowerInvariant(),
            Width = width > 0 ? width : 2.5f,
            Height = height > 0 ? height : 5.0f,
            LastStatusChangedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Updates the operational status and optional reservation/plate ownership metadata of the slot.
    /// </summary>
    /// <param name="newStatus">Target operational status.</param>
    /// <param name="plateNumber">Optional license plate currently occupying or holding the slot.</param>
    /// <param name="reservedBy">Optional user identifier owning a reservation hold.</param>
    /// <param name="reservedUntil">Optional hold expiration timestamp in UTC.</param>
    /// <param name="reservationId">Optional owning reservation identifier when <paramref name="newStatus"/> is <see cref="SlotStatus.Reserved"/>.</param>
    public void UpdateStatus(SlotStatus newStatus, string? plateNumber = null, Guid? reservedBy = null, DateTime? reservedUntil = null, Guid? reservationId = null)
    {
        Status = newStatus;
        PendingStatus = null;
        CurrentPlateNumber = plateNumber?.Trim();
        ReservedByUserId = reservedBy;
        ReservedByReservationId = newStatus == SlotStatus.Reserved ? reservationId : null;
        ReservedUntil = reservedUntil;
        LastStatusChangedAt = DateTime.UtcNow;
    }

    public void SetPendingStatus(SlotStatus? pendingStatus)
    {
        PendingStatus = pendingStatus;
    }

    /// <summary>
    /// Applies an admin status update, honoring the Safety Switch (OR-LOT-05) when the slot is currently
    /// Occupied or Reserved and the target status is Maintenance or Unavailable.
    /// Opening a slot with Safety Switch enabled clears its pending lock and preserves any current vehicle or booking.
    /// </summary>
    /// <param name="targetStatus">Requested operational status.</param>
    /// <param name="applySafetySwitch">Whether to preserve existing occupancy and holds.</param>
    /// <param name="previousStatusIfChanged">Previous status when a transition was applied.</param>
    /// <param name="safetySwitchArmed">Whether the requested lock was deferred until the slot is released.</param>
    public void ApplyAdminStatus(
        SlotStatus targetStatus,
        bool applySafetySwitch,
        out SlotStatus? previousStatusIfChanged,
        out bool safetySwitchArmed)
    {
        if (IsInUse && applySafetySwitch && targetStatus is SlotStatus.Maintenance or SlotStatus.Unavailable)
        {
            PendingStatus = targetStatus;
            previousStatusIfChanged = null;
            safetySwitchArmed = true;
            return;
        }

        safetySwitchArmed = false;
        PendingStatus = null;
        if (IsInUse && applySafetySwitch && targetStatus == SlotStatus.Available)
        {
            previousStatusIfChanged = null;
            return;
        }
        previousStatusIfChanged = Status != targetStatus ? Status : null;
        Status = targetStatus;

        if (targetStatus is SlotStatus.Available or SlotStatus.Maintenance or SlotStatus.Unavailable)
        {
            CurrentPlateNumber = null;
            ReservedByUserId = null;
            ReservedByReservationId = null;
            ReservedUntil = null;
        }

        LastStatusChangedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Updates the slot type, normalizing any unsupported legacy value to <see cref="SlotType.Standard"/>.
    /// </summary>
    /// <param name="slotType">The requested slot type.</param>
    public void UpdateSlotType(SlotType slotType)
    {
        SlotType = slotType.Normalize();
    }

    /// <summary>
    /// Transitions the slot into <see cref="SlotStatus.Reserved"/> for a specific reservation, user, and plate.
    /// </summary>
    /// <param name="userId">Customer user identifier.</param>
    /// <param name="plateNumber">Normalized vehicle plate number.</param>
    /// <param name="reservedUntil">Hold expiration timestamp in UTC.</param>
    /// <param name="reservationId">Optional owning reservation identifier.</param>
    public void MarkAsReserved(Guid userId, string? plateNumber, DateTime reservedUntil, Guid? reservationId = null)
    {
        Status = SlotStatus.Reserved;
        ReservedByUserId = userId;
        ReservedByReservationId = reservationId;
        CurrentPlateNumber = plateNumber?.Trim();
        ReservedUntil = reservedUntil;
        LastStatusChangedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Releases the slot back to <see cref="SlotStatus.Available"/> and clears reservation hold metadata.
    /// </summary>
    public void MarkAsAvailable()
    {
        Status = SlotStatus.Available;
        PendingStatus = null;
        CurrentPlateNumber = null;
        ReservedByUserId = null;
        ReservedByReservationId = null;
        ReservedUntil = null;
        LastStatusChangedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Places an indefinite internal hold on a penalty-zone slot while staff relocates a wrong-slot vehicle.
    /// Leaves <see cref="ReservedByReservationId"/> and <see cref="ReservedUntil"/> null so Booking hold expiry never touches it.
    /// </summary>
    /// <param name="plateNumber">License plate of the vehicle being relocated.</param>
    public void HoldForPenalty(string plateNumber)
    {
        Status = SlotStatus.Reserved;
        PendingStatus = null;
        CurrentPlateNumber = plateNumber.Trim();
        ReservedByUserId = null;
        ReservedByReservationId = null;
        ReservedUntil = null;
        LastStatusChangedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Marks a penalty-zone slot as occupied once staff finishes relocating the wrong-slot vehicle.
    /// </summary>
    /// <param name="plateNumber">License plate of the relocated vehicle.</param>
    public void OccupyForPenalty(string plateNumber)
    {
        Status = SlotStatus.Occupied;
        PendingStatus = null;
        CurrentPlateNumber = plateNumber.Trim();
        ReservedByUserId = null;
        ReservedByReservationId = null;
        ReservedUntil = null;
        LastStatusChangedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Releases an internal penalty hold back to <see cref="SlotStatus.Available"/> when a wrong-slot report is cancelled or rolled back.
    /// No-ops if the slot is held by a Booking reservation or already occupied.
    /// </summary>
    /// <returns><c>true</c> if the penalty hold was released; otherwise <c>false</c>.</returns>
    public bool ReleasePenaltyHold()
    {
        if (Status != SlotStatus.Reserved || ReservedByReservationId.HasValue || ReservedUntil.HasValue)
        {
            return false;
        }

        MarkAsAvailable();
        return true;
    }

    /// <summary>Occupied or Reserved slots cannot be deleted (OR-LOT-03).</summary>
    public bool IsInUse => Status is SlotStatus.Occupied or SlotStatus.Reserved;

    /// <summary>
    /// Updates the slot type and optional 2D/3D layout properties; null coordinates preserve existing values.
    /// </summary>
    /// <param name="slotType">Target slot type (normalized to Standard or EV).</param>
    /// <param name="isNearElevator">Whether the slot is near an elevator.</param>
    /// <param name="x">Optional 3D X coordinate.</param>
    /// <param name="y">Optional 3D Y coordinate.</param>
    /// <param name="z">Optional 3D Z coordinate.</param>
    /// <param name="rotationY">Optional 3D Y rotation.</param>
    /// <param name="row">Optional 2D grid row.</param>
    /// <param name="col">Optional 2D grid column.</param>
    /// <param name="orientation">Optional 2D orientation.</param>
    /// <param name="width">Optional slot width.</param>
    /// <param name="height">Optional slot length.</param>
    public void UpdateLayout(
        SlotType slotType,
        bool isNearElevator,
        float? x,
        float? y,
        float? z,
        float? rotationY,
        int? row = null,
        int? col = null,
        string? orientation = null,
        float? width = null,
        float? height = null,
        bool? isPenaltySlot = null)
    {
        SlotType = slotType.Normalize();
        IsNearElevator = isNearElevator;
        if (isPenaltySlot.HasValue)
        {
            IsPenaltySlot = isPenaltySlot.Value;
        }
        PositionX = x ?? PositionX;
        PositionY = y ?? PositionY;
        PositionZ = z ?? PositionZ;
        RotationY = rotationY ?? RotationY;
        Row = row ?? Row;
        Col = col ?? Col;
        if (!string.IsNullOrWhiteSpace(orientation))
        {
            Orientation = orientation.Trim().ToLowerInvariant();
        }

        if (width.HasValue && width.Value > 0)
        {
            Width = width.Value;
        }

        if (height.HasValue && height.Value > 0)
        {
            Height = height.Value;
        }
    }

    /// <summary>
    /// Sets whether this individual slot is designated as a penalty slot for relocated wrong-slot vehicles.
    /// </summary>
    /// <param name="isPenaltySlot"><c>true</c> to mark as a penalty slot; otherwise <c>false</c>.</param>
    public void SetPenaltySlot(bool isPenaltySlot)
    {
        IsPenaltySlot = isPenaltySlot;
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

    /// <summary>
    /// Computes effective slot status taking expired <c>ReservedUntil</c> holds into account alongside floor maintenance.
    /// </summary>
    /// <param name="status">Persisted slot status.</param>
    /// <param name="floorStatus">Parent floor status.</param>
    /// <param name="reservedUntilUtc">Optional hold expiration timestamp in UTC.</param>
    /// <param name="nowUtc">Current evaluation UTC timestamp.</param>
    /// <returns>Effective <see cref="SlotStatus"/>.</returns>
    public static SlotStatus EffectiveStatus(
        SlotStatus status,
        FloorStatus floorStatus,
        DateTime? reservedUntilUtc,
        DateTime nowUtc)
    {
        var baseStatus = status == SlotStatus.Reserved && reservedUntilUtc.HasValue && reservedUntilUtc.Value <= nowUtc
            ? SlotStatus.Available
            : status;
        return EffectiveStatus(baseStatus, floorStatus);
    }

    /// <summary><see cref="EffectiveStatus(SlotStatus, FloorStatus)"/> using the loaded floor (raw status when it is not loaded).</summary>
    public SlotStatus GetEffectiveStatus() => EffectiveStatus(Status, Floor?.Status ?? FloorStatus.Open);

    /// <summary><see cref="EffectiveStatus(SlotStatus, FloorStatus, DateTime?, DateTime)"/> using the loaded floor and current UTC time.</summary>
    /// <param name="nowUtc">Evaluation UTC timestamp for checking hold expiration.</param>
    /// <returns>Effective <see cref="SlotStatus"/>.</returns>
    public SlotStatus GetEffectiveStatus(DateTime nowUtc) =>
        EffectiveStatus(Status, Floor?.Status ?? FloorStatus.Open, ReservedUntil, nowUtc);
}
