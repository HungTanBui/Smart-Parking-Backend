namespace SmartParking.Notification.Domain.Entities;

/// <summary>
/// A user's channel choice. No row means the defaults (email and push on).
/// </summary>
public class NotificationPreference
{
    /// <summary>Owner user identifier.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Whether notification emails are enabled.</summary>
    public bool EmailEnabled { get; private set; } = true;

    /// <summary>Whether external push notifications are enabled.</summary>
    public bool PushEnabled { get; private set; } = true;

    /// <summary>Last update timestamp (UTC).</summary>
    public DateTime UpdatedAt { get; private set; }

    private NotificationPreference() { }

    /// <summary>
    /// Creates the preference row for a user.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="emailEnabled">Whether email is on.</param>
    /// <param name="now">Current time (UTC).</param>
    /// <param name="pushEnabled">Whether external push notifications are on.</param>
    /// <returns>The new preference.</returns>
    public static NotificationPreference Create(Guid userId, bool emailEnabled, DateTime now, bool pushEnabled = true) =>
        new() { UserId = userId, EmailEnabled = emailEnabled, PushEnabled = pushEnabled, UpdatedAt = now };

    /// <summary>
    /// Changes the channel choices.
    /// </summary>
    /// <param name="emailEnabled">Whether email is on.</param>
    /// <param name="now">Current time (UTC).</param>
    /// <param name="pushEnabled">Optional push toggle; null preserves the existing value.</param>
    public void Update(bool emailEnabled, DateTime now, bool? pushEnabled = null)
    {
        EmailEnabled = emailEnabled;
        if (pushEnabled.HasValue)
        {
            PushEnabled = pushEnabled.Value;
        }

        UpdatedAt = now;
    }
}
