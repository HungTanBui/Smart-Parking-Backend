namespace SmartParking.Parking.Domain.Enums;

/// <summary>
/// Vehicle types a lot accepts, stored as a bit mask. The current release only supports cars (OR-LOT-10).
/// </summary>
[Flags]
public enum SupportedVehicleTypes
{
    None = 0,
    Car = 1
}
