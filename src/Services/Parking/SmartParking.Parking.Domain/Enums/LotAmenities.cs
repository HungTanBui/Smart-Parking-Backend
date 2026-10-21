namespace SmartParking.Parking.Domain.Enums;

/// <summary>
/// Fixed list of lot amenities (OR-LOT-01), stored as a bit mask in one int column.
/// Add new values as the next power of two; never renumber existing ones.
/// </summary>
[Flags]
public enum LotAmenities
{
    None = 0,
    EvCharging = 1,
    AccessibleSlots = 2,
    Security24h = 4,
    Camera = 8
}
