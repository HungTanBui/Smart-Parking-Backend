using SmartParking.Domain.Base;

namespace SmartParking.Domain.Entities;

public class ParkingTicket : BaseEntity
{
    public string LicensePlate { get; set; } = string.Empty;
    public DateTime CheckInTime { get; set; }
    public string SlotNumber { get; set; } = string.Empty;
}
