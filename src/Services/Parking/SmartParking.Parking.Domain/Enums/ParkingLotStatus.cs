namespace SmartParking.Parking.Domain.Enums;

/// <summary>
/// Operating status of a parking lot (SRS 3.7.2). Closed / Maintenance block new check-ins and bookings.
/// </summary>
public enum ParkingLotStatus : byte
{
    Open = 0,
    Closed = 1,
    Maintenance = 2
}
