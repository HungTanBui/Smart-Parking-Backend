namespace SmartParking.Booking.Domain.Enums;

/// <summary>
/// Lifecycle status of a monthly parking subscription.
/// </summary>
public enum SubscriptionStatus : byte
{
    /// <summary>
    /// Initial registration created and awaiting payment within the 15-minute hold window.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Paid and active (valid during [StartDate, EndDate)).
    /// </summary>
    Active = 1,

    /// <summary>
    /// Either the initial payment hold expired before payment, or the subscription period ended.
    /// </summary>
    Expired = 2,

    /// <summary>
    /// Cancelled by the user or system.
    /// </summary>
    Cancelled = 3,

    /// <summary>
    /// Failed due to a slot hold or concurrency conflict.
    /// </summary>
    Failed = 4
}
