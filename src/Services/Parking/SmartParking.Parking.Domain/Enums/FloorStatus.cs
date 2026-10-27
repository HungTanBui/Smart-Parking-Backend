namespace SmartParking.Parking.Domain.Enums;

/// <summary>
/// Operating status of a floor. A floor under maintenance takes no new check-in or booking: its free slots are
/// reported as Maintenance, while parked and reserved cars keep their slot until they leave.
/// </summary>
public enum FloorStatus : byte
{
    Open = 0,
    Maintenance = 1
}
