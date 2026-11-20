namespace SmartParking.Booking.Domain.Enums;

/// <summary>
/// Defines the slot allocation mode of a monthly parking subscription.
/// </summary>
public enum SubscriptionPlanType : byte
{
    /// <summary>
    /// Fixed slot plan: a specific parking slot is exclusively reserved for the subscriber 24/7.
    /// </summary>
    Fixed = 0,

    /// <summary>
    /// Random/flexible slot plan: no specific slot is locked; the subscriber can park in any available slot at check-in.
    /// </summary>
    Random = 1
}
