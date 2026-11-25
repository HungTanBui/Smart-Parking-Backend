namespace SmartParking.Booking.Domain.Enums;

/// <summary>
/// Type of a monthly subscription payment order.
/// </summary>
public enum SubscriptionOrderType : byte
{
    /// <summary>
    /// Initial purchase of a monthly subscription.
    /// </summary>
    Registration = 0,

    /// <summary>
    /// Extension (renewal) of an existing monthly subscription.
    /// </summary>
    Renewal = 1
}

/// <summary>
/// Payment status of a monthly subscription order.
/// </summary>
public enum SubscriptionOrderStatus : byte
{
    /// <summary>
    /// Waiting for payment within the 15-minute hold window.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Payment completed and applied to the subscription.
    /// </summary>
    Paid = 1,

    /// <summary>
    /// Hold window expired before payment completed.
    /// </summary>
    Expired = 2,

    /// <summary>
    /// Cancelled by the user.
    /// </summary>
    Cancelled = 3,

    /// <summary>
    /// Failed during processing.
    /// </summary>
    Failed = 4
}
