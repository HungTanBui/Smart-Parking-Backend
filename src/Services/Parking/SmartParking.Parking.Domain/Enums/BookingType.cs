namespace SmartParking.Parking.Domain.Enums;

/// <summary>
/// How a reservation is priced: by time used, or one slot kept 24/7 for a calendar month at the lot's monthly fee.
/// </summary>
public enum BookingType : byte
{
    Hourly = 0,
    Monthly = 1
}
