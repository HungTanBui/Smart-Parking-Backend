namespace SmartParking.Booking.Domain.Enums;

/// <summary>
/// Defines the slot allocation mode of a monthly parking subscription.
/// </summary>
public enum SubscriptionPlanType : byte
{
    /// <summary>
    /// Legacy fixed slot plan (discontinued for new subscriptions; retained for historical records).
    /// </summary>
    Fixed = 0,

    /// <summary>
    /// Random/flexible slot plan: no specific slot is locked; the subscriber can park in any available slot at check-in.
    /// </summary>
    Random = 1
}
