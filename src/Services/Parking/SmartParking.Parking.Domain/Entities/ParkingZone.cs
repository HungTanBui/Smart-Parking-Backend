namespace SmartParking.Parking.Domain.Entities;

public class ParkingZone
{
    public Guid Id { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public Guid FloorId { get; private set; }
    public string ZoneCode { get; private set; } = string.Empty;
    public string ZoneName { get; private set; } = string.Empty;
    public string? Description { get; private set; }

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
}
