namespace SmartParking.Notification.Domain.Entities;

/// <summary>
/// A user's channel choice. No row means the defaults (email on).
/// </summary>
public class NotificationPreference
{
    public Guid UserId { get; private set; }
    public bool EmailEnabled { get; private set; } = true;
    public DateTime UpdatedAt { get; private set; }

    private NotificationPreference() { }

    /// <summary>
    /// Creates the preference row for a user.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="emailEnabled">Whether email is on.</param>
    /// <param name="now">Current time (UTC).</param>
    /// <returns>The new preference.</returns>
    public static NotificationPreference Create(Guid userId, bool emailEnabled, DateTime now) =>
        new() { UserId = userId, EmailEnabled = emailEnabled, UpdatedAt = now };

    /// <summary>
    /// Changes the email choice.
    /// </summary>
    /// <param name="emailEnabled">Whether email is on.</param>
    /// <param name="now">Current time (UTC).</param>
    public void Update(bool emailEnabled, DateTime now)
    {
        EmailEnabled = emailEnabled;
        UpdatedAt = now;
    }
}
