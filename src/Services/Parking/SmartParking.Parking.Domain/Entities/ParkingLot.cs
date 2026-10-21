namespace SmartParking.Parking.Domain.Entities;

public class ParkingLot
{
    public Guid Id { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Address { get; private set; } = string.Empty;
    public int TotalFloors { get; private set; }
    public int TotalCapacity { get; private set; }
    public float Width { get; private set; }
    public float Depth { get; private set; }
    public float FloorHeight { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    public ICollection<ParkingFloor> Floors { get; private set; } = new List<ParkingFloor>();
    public ICollection<ParkingZone> Zones { get; private set; } = new List<ParkingZone>();
    public ICollection<ParkingSlot> Slots { get; private set; } = new List<ParkingSlot>();

    private ParkingLot() { }

    public static ParkingLot Create(
        string code,
        string name,
        string address,
        int totalFloors = 4,
        float width = 86f,
        float depth = 42f,
        float floorHeight = 3.8f,
        double? latitude = null,
        double? longitude = null)
    {
        return new ParkingLot
        {
            Id = Guid.NewGuid(),
            Code = code.Trim(),
            Name = name.Trim(),
            Address = address.Trim(),
            TotalFloors = totalFloors,
            Width = width,
            Depth = depth,
            FloorHeight = floorHeight,
            Latitude = latitude,
            Longitude = longitude,
            CreatedAt = DateTime.UtcNow
        };
    }

    public void UpdateCoordinates(double? latitude, double? longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
    }

    public void UpdateCapacity(int capacity)
    {
        TotalCapacity = capacity;
    }
}
