namespace SmartParking.Parking.Domain.Enums;

/// <summary>
/// Slot type. The numeric values are read by the 3D viewer: never renumber, only append.
/// </summary>
public enum SlotType : byte
{
    Standard = 0,
    VIP = 1,

    /// <summary>Slot for people with disabilities (SRS "accessible").</summary>
    Handicap = 2,

    EV = 3,

    /// <summary>Reserved for monthly subscribers (SRS "subscription-only").</summary>
    SubscriptionOnly = 4,

    /// <summary>Dedicated 2-wheeler / motorbike bay.</summary>
    Motorbike = 5
}
