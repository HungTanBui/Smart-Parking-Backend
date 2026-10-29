namespace SmartParking.Parking.Domain.Entities;

public class StaffAssignment
{
    public Guid Id { get; private set; }
    public Guid StaffUserId { get; private set; }
    public Guid ParkingLotId { get; private set; }
    public DateTimeOffset AssignedFrom { get; private set; }
    public DateTimeOffset? AssignedTo { get; private set; }
    public bool IsActive { get; private set; }
    public Guid? AssignedBy { get; private set; }
    public string? Note { get; private set; }

    // Navigation
    public ParkingLot ParkingLot { get; private set; } = null!;

    private StaffAssignment() { } // EF Core constructor

    /// <summary>
    /// Creates a new active staff assignment for a parking lot.
    /// </summary>
    /// <param name="staffUserId">The unique identifier of the staff user.</param>
    /// <param name="parkingLotId">The unique identifier of the assigned parking lot.</param>
    /// <param name="assignedBy">The optional unique identifier of the administrator who assigned the staff member.</param>
    /// <param name="note">Optional note or handover instructions for this shift/assignment.</param>
    /// <param name="assignedFrom">The start time of the assignment (defaults to UTC now).</param>
    /// <returns>A new <see cref="StaffAssignment"/> instance.</returns>
    public static StaffAssignment Create(
        Guid staffUserId,
        Guid parkingLotId,
        Guid? assignedBy = null,
        string? note = null,
        DateTimeOffset? assignedFrom = null)
    {
        return new StaffAssignment
        {
            Id = Guid.NewGuid(),
            StaffUserId = staffUserId,
            ParkingLotId = parkingLotId,
            AssignedFrom = assignedFrom ?? DateTimeOffset.UtcNow,
            AssignedTo = null,
            IsActive = true,
            AssignedBy = assignedBy,
            Note = note?.Trim()
        };
    }

    /// <summary>
    /// Deactivates this staff assignment, marking it as ended.
    /// </summary>
    /// <param name="assignedTo">The end timestamp (defaults to UTC now).</param>
    /// <param name="note">Optional reason or final note for deactivation.</param>
    public void Deactivate(DateTimeOffset? assignedTo = null, string? note = null)
    {
        IsActive = false;
        AssignedTo = assignedTo ?? DateTimeOffset.UtcNow;
        if (!string.IsNullOrWhiteSpace(note))
        {
            Note = note.Trim();
        }
    }

    /// <summary>
    /// Replaces the shift note of this assignment; blank clears it.
    /// </summary>
    /// <param name="note">The new note (max 500 characters, checked by the caller).</param>
    public void UpdateNote(string? note)
    {
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    /// <summary>
    /// Sets the associated parking lot navigation reference.
    /// </summary>
    /// <param name="lot">The parking lot entity instance.</param>
    public void SetParkingLot(ParkingLot lot)
    {
        ParkingLot = lot;
    }
}
