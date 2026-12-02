namespace SmartParking.Parking.Domain.Entities;

public class ParkingZone
{
    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public Guid FloorId { get; private set; }

    /// <summary>Unique among the lot's active zones; part of the slot codes, so it never changes.</summary>
    public string ZoneCode { get; private set; } = string.Empty;

    public string ZoneName { get; private set; } = string.Empty;
    public string? Description { get; private set; }

    /// <summary>False once deleted (soft delete): hidden everywhere, data kept.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>True when this zone is reserved exclusively for relocated wrong-slot vehicles.</summary>
    public bool IsPenaltyZone { get; private set; }

    public ParkingLot ParkingLot { get; private set; } = null!;
    public ParkingFloor Floor { get; private set; } = null!;
    public ICollection<ParkingSlot> Slots { get; private set; } = new List<ParkingSlot>();

    private ParkingZone() { }

    /// <summary>
    /// Creates a new <see cref="ParkingZone"/> within a floor of a parking lot.
    /// </summary>
    /// <param name="parkingLotId">Parent parking lot identifier.</param>
    /// <param name="floorId">Parent floor identifier.</param>
    /// <param name="zoneCode">Unique zone code within the lot.</param>
    /// <param name="zoneName">Display name of the zone.</param>
    /// <param name="description">Optional zone description.</param>
    /// <param name="isPenaltyZone">Whether this zone is a dedicated penalty/impound zone.</param>
    /// <returns>The created <see cref="ParkingZone"/>.</returns>
    public static ParkingZone Create(
        Guid parkingLotId,
        Guid floorId,
        string zoneCode,
        string zoneName,
        string? description = null,
        bool isPenaltyZone = false)
    {
        return new ParkingZone
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            FloorId = floorId,
            ZoneCode = zoneCode.Trim().ToUpperInvariant(),
            ZoneName = zoneName.Trim(),
            Description = description?.Trim(),
            IsPenaltyZone = isPenaltyZone
        };
    }

    /// <summary>
    /// Updates mutable zone metadata.
    /// </summary>
    /// <param name="zoneName">Updated zone display name.</param>
    /// <param name="description">Updated optional description.</param>
    /// <param name="isPenaltyZone">Optional flag to update whether this zone is a penalty zone.</param>
    public void Update(string zoneName, string? description, bool? isPenaltyZone = null)
    {
        ZoneName = zoneName.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (isPenaltyZone.HasValue)
        {
            IsPenaltyZone = isPenaltyZone.Value;
        }
    }

    public void Deactivate()
    {
        IsActive = false;
    }
}
