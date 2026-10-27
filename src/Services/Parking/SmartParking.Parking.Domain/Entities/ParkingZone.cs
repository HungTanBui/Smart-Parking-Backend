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

    public ParkingLot ParkingLot { get; private set; } = null!;
    public ParkingFloor Floor { get; private set; } = null!;
    public ICollection<ParkingSlot> Slots { get; private set; } = new List<ParkingSlot>();

    private ParkingZone() { }

    public static ParkingZone Create(
        Guid parkingLotId,
        Guid floorId,
        string zoneCode,
        string zoneName,
        string? description = null)
    {
        return new ParkingZone
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            FloorId = floorId,
            ZoneCode = zoneCode.Trim().ToUpperInvariant(),
            ZoneName = zoneName.Trim(),
            Description = description?.Trim()
        };
    }

    public void Update(string zoneName, string? description)
    {
        ZoneName = zoneName.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
    }

    public void Deactivate()
    {
        IsActive = false;
    }
}
