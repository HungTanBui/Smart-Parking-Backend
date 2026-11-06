using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Services;

namespace SmartParking.Parking.Domain.Entities;

public class ShiftAssignment
{
    public Guid Id { get; private set; }
    public Guid ShiftId { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public Guid StaffUserId { get; private set; }
    public DateOnly WorkDate { get; private set; }
    public ShiftPosition Position { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public int BreakMinutes { get; private set; }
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
        ShiftPosition position,
        string? note,
        Guid assignedBy,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(shift);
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
            Position = position,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            StartsAt = startsAt,
            EndsAt = endsAt,
            BreakMinutes = shift.BreakMinutes,
            AssignedBy = assignedBy,
            CreatedAt = createdAt.ToUniversalTime()
        };
    }
}
