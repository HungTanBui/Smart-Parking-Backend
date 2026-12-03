namespace SmartParking.Notification.Domain.Enums;

/// <summary>
/// What a notification is about. Stored as a string.
/// </summary>
public enum NotificationCategory
{
    /// <summary>Reservation lifecycle (created, confirmed, cancelled, expired).</summary>
    Booking,

    /// <summary>Payment outcome.</summary>
    Payment,

    /// <summary>Vehicle check-in and check-out.</summary>
    Session,

    /// <summary>Work shifts: changes, replacements, leave decisions, absence alerts.</summary>
    Shift
}

/// <summary>
/// Email side of a notification. Stored as a string.
/// </summary>
public enum EmailDeliveryStatus
{
    /// <summary>The caller did not ask for an email.</summary>
    NotRequested,

    /// <summary>No usable address (unknown, locked or blank) or SMTP is not configured.</summary>
    Skipped,

    /// <summary>Queued for the background sender.</summary>
    Pending,

    /// <summary>Handed to the SMTP server.</summary>
    Sent,

    /// <summary>Sending failed; no retry yet.</summary>
    Failed,

    /// <summary>The user turned notification email off.</summary>
    Disabled
}

/// <summary>
/// External push delivery status of a notification. Stored as a string.
/// </summary>
public enum PushDeliveryStatus
{
    /// <summary>The caller did not request an external push.</summary>
    NotRequested,

    /// <summary>The user turned push notifications off (non-high priority).</summary>
    Disabled,

    /// <summary>Queued for the background push sender.</summary>
    Pending,

    /// <summary>No active push devices or push sender is not configured.</summary>
    Skipped,

    /// <summary>Delivered to at least one push subscription endpoint.</summary>
    Sent,

    /// <summary>Delivery failed across all attempted push subscriptions.</summary>
    Failed
}

/// <summary>
/// Urgency level of a notification. Stored as a string.
/// </summary>
public enum NotificationPriority
{
    /// <summary>Standard priority; respects user push opt-out preferences.</summary>
    Normal,

    /// <summary>High priority; bypasses push opt-out preference and sets high urgency.</summary>
    High
}

/// <summary>
/// Target push delivery platform for a registered user device. Stored as a string.
/// </summary>
public enum PushPlatform
{
    /// <summary>Browser Web Push subscription using VAPID (RFC 8291/8292).</summary>
    WebPush,

    /// <summary>Firebase Cloud Messaging device registration token.</summary>
    Fcm
}
