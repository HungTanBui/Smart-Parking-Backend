namespace SmartParking.Session.Domain.Entities;

/// <summary>
/// Tracks the most recent pre-expiry reminder dispatched for an active parking session
/// without mutating <see cref="ParkingSession.RowVersion"/> on the parent session row.
/// </summary>
public class SessionPreExpiryReminder
{
    /// <summary>Parent <see cref="ParkingSession.Id"/> (primary and foreign key).</summary>
    public Guid SessionId { get; private set; }

    /// <summary>Booked end time (UTC) for which the reminder was sent.</summary>
    public DateTime LastBookedEndTimeUtc { get; private set; }

    /// <summary>Configured warning lead time in minutes for which the reminder was sent.</summary>
    public int LastWarningMinutes { get; private set; }

    /// <summary>UTC timestamp when the reminder claim/dispatch occurred.</summary>
    public DateTime SentAtUtc { get; private set; }

    private SessionPreExpiryReminder() { }

    /// <summary>Creates a new reminder tracking record.</summary>
    public static SessionPreExpiryReminder Create(
        Guid sessionId,
        DateTime bookedEndTimeUtc,
        int warningMinutes,
        DateTime sentAtUtc) =>
        new()
        {
            SessionId = sessionId,
            LastBookedEndTimeUtc = DateTime.SpecifyKind(bookedEndTimeUtc, DateTimeKind.Utc),
            LastWarningMinutes = warningMinutes,
            SentAtUtc = DateTime.SpecifyKind(sentAtUtc, DateTimeKind.Utc)
        };

    /// <summary>Updates tracking fields when a session's booked end time or warning milestone changes.</summary>
    public void UpdateMilestone(DateTime bookedEndTimeUtc, int warningMinutes, DateTime sentAtUtc)
    {
        LastBookedEndTimeUtc = DateTime.SpecifyKind(bookedEndTimeUtc, DateTimeKind.Utc);
        LastWarningMinutes = warningMinutes;
        SentAtUtc = DateTime.SpecifyKind(sentAtUtc, DateTimeKind.Utc);
    }
}
