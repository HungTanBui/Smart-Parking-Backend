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
    Session
}

/// <summary>
/// Email side of a notification. Stored as a string.
/// </summary>
public enum EmailDeliveryStatus
{
    /// <summary>The caller did not ask for an email.</summary>
    NotRequested,

    /// <summary>The user turned email off, or there is no usable address or SMTP setup.</summary>
    Skipped,

    /// <summary>Queued for the background sender.</summary>
    Pending,

    /// <summary>Handed to the SMTP server.</summary>
    Sent,

    /// <summary>Sending failed; no retry yet.</summary>
    Failed
}
