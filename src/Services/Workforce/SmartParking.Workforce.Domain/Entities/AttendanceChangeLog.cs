using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Entities;

public class AttendanceChangeLog
{
    public Guid Id { get; private set; }
    public Guid ShiftAssignmentId { get; private set; }
    public Guid ChangedBy { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }
    public DateTimeOffset? OldClockIn { get; private set; }
    public DateTimeOffset? OldClockOut { get; private set; }
    public DateTimeOffset? NewClockIn { get; private set; }
    public DateTimeOffset? NewClockOut { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public AttendanceChangeSource Source { get; private set; }

    public ShiftAssignment ShiftAssignment { get; private set; } = null!;

    private AttendanceChangeLog()
    {
    }

    /// <summary>
    /// Creates an immutable attendance time change log entry.
    /// </summary>
    /// <param name="shiftAssignmentId">The shift assignment identifier.</param>
    /// <param name="changedBy">The user who made the change.</param>
    /// <param name="changedAt">The UTC change timestamp.</param>
    /// <param name="oldClockIn">The previous clock-in time.</param>
    /// <param name="oldClockOut">The previous clock-out time.</param>
    /// <param name="newClockIn">The replacement clock-in time.</param>
    /// <param name="newClockOut">The replacement clock-out time.</param>
    /// <param name="reason">The change reason.</param>
    /// <param name="source">The source of the change.</param>
    /// <returns>A change log entry.</returns>
    public static AttendanceChangeLog Create(
        Guid shiftAssignmentId,
        Guid changedBy,
        DateTimeOffset changedAt,
        DateTimeOffset? oldClockIn,
        DateTimeOffset? oldClockOut,
        DateTimeOffset? newClockIn,
        DateTimeOffset? newClockOut,
        string reason,
        AttendanceChangeSource source)
    {
        if (shiftAssignmentId == Guid.Empty)
        {
            throw new ArgumentException("Shift assignment ID is required.", nameof(shiftAssignmentId));
        }

        if (changedBy == Guid.Empty)
        {
            throw new ArgumentException("Changing user ID is required.", nameof(changedBy));
        }

        var trimmedReason = reason?.Trim();
        if (trimmedReason is null || trimmedReason.Length is < 5 or > 500)
        {
            throw new ArgumentException("Change reason must contain between 5 and 500 characters.", nameof(reason));
        }

        if (newClockIn.HasValue && newClockOut.HasValue && newClockIn.Value > newClockOut.Value)
        {
            throw new ArgumentException("New clock-in cannot be after clock-out.", nameof(newClockOut));
        }

        return new AttendanceChangeLog
        {
            Id = Guid.NewGuid(),
            ShiftAssignmentId = shiftAssignmentId,
            ChangedBy = changedBy,
            ChangedAt = changedAt.ToUniversalTime(),
            OldClockIn = oldClockIn?.ToUniversalTime(),
            OldClockOut = oldClockOut?.ToUniversalTime(),
            NewClockIn = newClockIn?.ToUniversalTime(),
            NewClockOut = newClockOut?.ToUniversalTime(),
            Reason = trimmedReason,
            Source = source
        };
    }
}
