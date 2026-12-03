namespace SmartParking.Booking.Application.Common.Options;

/// <summary>
/// Booking behaviour switches and policy settings, read from the <c>Booking</c> configuration section.
/// </summary>
public sealed class BookingOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Booking";

    /// <summary>Default strict upper-bound percentage of lot capacity reserved for monthly subscriptions (&lt; 30%).</summary>
    public const int DefaultMaxLotCapacityPercent = 30;

    /// <summary>Default lead time (in days) before subscription expiry to send a reminder notification.</summary>
    public const int DefaultExpiringReminderDaysBefore = 3;

    /// <summary>Default polling interval (in minutes) for scanning expiring monthly subscriptions.</summary>
    public const int DefaultExpiringReminderIntervalMinutes = 15;

    /// <summary>
    /// When true (default), a pending reservation is refused until the customer has accepted the lot's parking
    /// policy in force. When false, Parking is not asked and reservations behave as before the policy feature.
    /// </summary>
    public bool RequirePolicyConsent { get; init; } = true;

    /// <summary>
    /// Exclusive upper bound percentage of usable lot capacity allowed for live monthly subscriptions
    /// (liveSubscriptions / lotCapacity &lt; MaxLotCapacityPercent / 100.0). Default is 30 (strictly less than 30%).
    /// </summary>
    public int MaxLotCapacityPercent { get; init; } = DefaultMaxLotCapacityPercent;

    /// <summary>
    /// Number of days prior to <c>EndDate</c> when an active monthly subscription reminder is dispatched.
    /// Default is 3 days.
    /// </summary>
    public int ExpiringReminderDaysBefore { get; init; } = DefaultExpiringReminderDaysBefore;

    /// <summary>
    /// Background worker scan interval in minutes for monthly subscription expiry reminders. Default is 15 minutes.
    /// </summary>
    public int ExpiringReminderIntervalMinutes { get; init; } = DefaultExpiringReminderIntervalMinutes;
}
