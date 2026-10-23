namespace SmartParking.Parking.Domain.Enums;

/// <summary>
/// Vehicle types a lot accepts, stored as a bit mask (Car = 1, Motorbike = 2).
/// </summary>
[Flags]
public enum SupportedVehicleTypes
{
    None = 0,
    Car = 1,
    Motorbike = 2
}
