using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Domain.Entities;

public class ShiftAssignment
{
    public Guid Id { get; private set; }
    public Guid ShiftId { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public Guid StaffUserId { get; private set; }
    public DateOnly WorkDate { get; private set; }
    public Guid PositionId { get; private set; }

    /// <summary>Snapshot of the position name when assigned, so renaming a position does not rewrite history.</summary>
    public string PositionName { get; private set; } = string.Empty;
    public string? Note { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public int BreakMinutes { get; private set; }

    /// <summary>Snapshot of when the fixed break starts (UTC); null when the shift has no break.</summary>
    public DateTimeOffset? BreakStartsAt { get; private set; }

    public Guid AssignedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public Shift Shift { get; private set; } = null!;

    private ShiftAssignment()
    {
    }

    /// <summary>
    /// Creates an assignment using a snapshot of the supplied shift definition.
    /// </summary>
    /// <param name="shift">The shift definition to snapshot.</param>
    /// <param name="staffUserId">The assigned staff user identifier.</param>
    /// <param name="workDate">The Vietnam work date on which the shift starts.</param>
    /// <param name="position">The assigned position.</param>
    /// <param name="note">Optional assignment note.</param>
    /// <param name="assignedBy">The assigning manager identifier.</param>
    /// <param name="createdAt">The UTC creation timestamp.</param>
    /// <returns>A new shift assignment.</returns>
    public static ShiftAssignment Create(
        Shift shift,
        Guid staffUserId,
        DateOnly workDate,
        LotPosition position,
        string? note,
        Guid assignedBy,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(shift);
        ArgumentNullException.ThrowIfNull(position);
        if (position.ParkingLotId != shift.ParkingLotId)
        {
            throw new ArgumentException("The position belongs to another parking lot.", nameof(position));
        }

        if (shift.Id == Guid.Empty || shift.ParkingLotId == Guid.Empty)
        {
            throw new ArgumentException("A persisted shift is required.", nameof(shift));
        }

        if (staffUserId == Guid.Empty)
        {
            throw new ArgumentException("Staff user ID is required.", nameof(staffUserId));
        }

        if (assignedBy == Guid.Empty)
        {
            throw new ArgumentException("Assigning user ID is required.", nameof(assignedBy));
        }

        if (note?.Trim().Length > 500)
        {
            throw new ArgumentException("Assignment note cannot exceed 500 characters.", nameof(note));
        }

        var (startsAt, endsAt) = ShiftClock.ToWorkWindow(workDate, shift.StartTime, shift.EndTime);
        return new ShiftAssignment
        {
            Id = Guid.NewGuid(),
            ShiftId = shift.Id,
            ParkingLotId = shift.ParkingLotId,
            StaffUserId = staffUserId,
            WorkDate = workDate,
            PositionId = position.Id,
            PositionName = position.Name,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            StartsAt = startsAt,
            EndsAt = endsAt,
            BreakMinutes = shift.BreakMinutes,
            BreakStartsAt = shift.BreakOffsetMinutes is { } offset ? startsAt.AddMinutes(offset) : null,
            AssignedBy = assignedBy,
            CreatedAt = createdAt.ToUniversalTime()
        };
    }

    /// <summary>
    /// Hands the shift to another staff member (approved shift swap). Only a shift that has not started can move.
    /// </summary>
    /// <param name="staffUserId">The new staff member.</param>
    /// <param name="by">The manager approving it.</param>
    /// <param name="now">The current time.</param>
    /// <exception cref="ArgumentException">No staff member given.</exception>
    /// <exception cref="InvalidOperationException">The shift has already started.</exception>
    public void Reassign(Guid staffUserId, Guid by, DateTimeOffset now)
    {
        if (staffUserId == Guid.Empty)
        {
            throw new ArgumentException("Staff user ID is required.", nameof(staffUserId));
        }

        if (now >= StartsAt)
        {
            throw new InvalidOperationException("A shift that has started cannot be handed over.");
        }

        StaffUserId = staffUserId;
        AssignedBy = by;
    }
}
