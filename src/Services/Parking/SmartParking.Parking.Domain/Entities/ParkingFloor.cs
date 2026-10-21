namespace SmartParking.Parking.Domain.Entities;

public class ParkingFloor
{
    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public int FloorNumber { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string ShortName { get; private set; } = string.Empty;

    /// <summary>Prefix of the slot codes on this floor ("G" in "G-A01"). Fixed once the floor is created.</summary>
    public string SlotPrefix { get; private set; } = string.Empty;

    public float Elevation { get; private set; }
    public bool IsRooftop { get; private set; }

    /// <summary>False once deleted (soft delete): hidden everywhere, data kept.</summary>
    public bool IsActive { get; private set; } = true;

    public ParkingLot ParkingLot { get; private set; } = null!;
    public ICollection<ParkingZone> Zones { get; private set; } = new List<ParkingZone>();
    public ICollection<ParkingSlot> Slots { get; private set; } = new List<ParkingSlot>();

    private ParkingFloor() { }

    public static ParkingFloor Create(
        Guid parkingLotId,
        int floorNumber,
        string name,
        string shortName,
        string slotPrefix,
        float elevation,
        bool isRooftop = false)
    {
        return new ParkingFloor
        {
            Id = Guid.NewGuid(),
            ParkingLotId = parkingLotId,
            FloorNumber = floorNumber,
            Name = name.Trim(),
            ShortName = shortName.Trim(),
            SlotPrefix = slotPrefix.Trim(),
            Elevation = elevation,
            IsRooftop = isRooftop
        };
    }

    public void Update(int floorNumber, string name, string shortName, float elevation, bool isRooftop)
    {
        FloorNumber = floorNumber;
        Name = name.Trim();
        ShortName = shortName.Trim();
        Elevation = elevation;
        IsRooftop = isRooftop;
    }

    public void Deactivate()
    {
        IsActive = false;
    }
}
