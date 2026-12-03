namespace SmartParking.Workforce.Domain.Entities;

/// <summary>
/// Immutable audit entry recorded whenever a staff member on a shift assignment is replaced.
/// </summary>
public class ShiftReplacementLog
{
    /// <summary>Maximum allowed length for a replacement reason.</summary>
    public const int ReasonMaxLength = 200;

    /// <summary>Gets the replacement log identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the shift assignment identifier.</summary>
    public Guid AssignmentId { get; private set; }

    /// <summary>Gets the parking lot identifier.</summary>
    public Guid ParkingLotId { get; private set; }

    /// <summary>Gets the outgoing staff member identifier.</summary>
    public Guid FromStaffUserId { get; private set; }

    /// <summary>Gets the incoming replacement staff member identifier.</summary>
    public Guid ToStaffUserId { get; private set; }

    /// <summary>Gets the replacement reason.</summary>
    public string Reason { get; private set; } = string.Empty;

    /// <summary>Gets the manager identifier who made the replacement.</summary>
    public Guid ChangedBy { get; private set; }

    /// <summary>Gets the UTC timestamp when the replacement occurred.</summary>
    public DateTimeOffset ChangedAt { get; private set; }

    private ShiftReplacementLog()
    {
    }

    /// <summary>
    /// Creates an immutable shift replacement audit log entry.
    /// </summary>
    /// <param name="assignmentId">The shift assignment identifier.</param>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="fromStaffUserId">The outgoing staff member identifier.</param>
    /// <param name="toStaffUserId">The incoming staff member identifier.</param>
    /// <param name="reason">The replacement reason (1 to 200 characters after trimming).</param>
    /// <param name="changedBy">The manager identifier performing the change.</param>
    /// <param name="changedAt">The timestamp of the change.</param>
    /// <returns>A validated <see cref="ShiftReplacementLog"/> instance.</returns>
    /// <exception cref="ArgumentException">Any identifier is empty, both staff IDs match, or the reason is blank or exceeds 200 characters.</exception>
    public static ShiftReplacementLog Create(
        Guid assignmentId,
        Guid parkingLotId,
        Guid fromStaffUserId,
        Guid toStaffUserId,
        string reason,
        Guid changedBy,
        DateTimeOffset changedAt)
    {
        if (assignmentId == Guid.Empty)
        {
            throw new ArgumentException("Assignment ID is required.", nameof(assignmentId));
        }

        if (parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("Parking lot ID is required.", nameof(parkingLotId));
        }

        if (fromStaffUserId == Guid.Empty)
        {
            throw new ArgumentException("Original staff user ID is required.", nameof(fromStaffUserId));
        }

        if (toStaffUserId == Guid.Empty)
        {
            throw new ArgumentException("Replacement staff user ID is required.", nameof(toStaffUserId));
        }

        if (fromStaffUserId == toStaffUserId)
        {
            throw new ArgumentException("Replacement staff must differ from current staff.", nameof(toStaffUserId));
        }

        if (changedBy == Guid.Empty)
        {
            throw new ArgumentException("ChangedBy user ID is required.", nameof(changedBy));
        }

        var trimmedReason = (reason ?? string.Empty).Trim();
        if (trimmedReason.Length is < 1 or > ReasonMaxLength)
        {
            throw new ArgumentException($"Replacement reason must contain between 1 and {ReasonMaxLength} characters.", nameof(reason));
        }

        return new ShiftReplacementLog
        {
            Id = Guid.NewGuid(),
            AssignmentId = assignmentId,
            ParkingLotId = parkingLotId,
            FromStaffUserId = fromStaffUserId,
            ToStaffUserId = toStaffUserId,
            Reason = trimmedReason,
            ChangedBy = changedBy,
            ChangedAt = changedAt.ToUniversalTime()
        };
    }
}
