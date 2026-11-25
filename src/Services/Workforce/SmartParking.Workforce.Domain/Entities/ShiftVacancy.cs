using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Entities;

/// <summary>
/// Represents an open, filled, or dismissed shift slot left without an assigned staff member.
/// </summary>
public class ShiftVacancy
{
    /// <summary>Maximum allowed length for the snapshotted shift name.</summary>
    public const int ShiftNameMaxLength = 100;

    /// <summary>Gets the vacancy identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the parking lot identifier.</summary>
    public Guid ParkingLotId { get; private set; }

    /// <summary>Gets the shift template identifier.</summary>
    public Guid ShiftId { get; private set; }

    /// <summary>Gets the snapshotted shift name when the vacancy was created.</summary>
    public string ShiftName { get; private set; } = string.Empty;

    /// <summary>Gets the Vietnam work date of the shift.</summary>
    public DateOnly WorkDate { get; private set; }

    /// <summary>Gets the duty position identifier.</summary>
    public Guid PositionId { get; private set; }

    /// <summary>Gets the snapshotted duty position name.</summary>
    public string PositionName { get; private set; } = string.Empty;

    /// <summary>Gets the UTC start timestamp of the shift.</summary>
    public DateTimeOffset StartsAt { get; private set; }

    /// <summary>Gets the UTC end timestamp of the shift.</summary>
    public DateTimeOffset EndsAt { get; private set; }

    /// <summary>Gets the staff user identifier who previously held the shift.</summary>
    public Guid FormerStaffUserId { get; private set; }

    /// <summary>Gets the reason the shift became vacant.</summary>
    public VacancyReason Reason { get; private set; }

    /// <summary>Gets the leave request identifier when <see cref="Reason"/> is <see cref="VacancyReason.Leave"/>.</summary>
    public Guid? LeaveRequestId { get; private set; }

    /// <summary>Gets the UTC timestamp when the vacancy was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets the user identifier that caused the vacancy.</summary>
    public Guid CreatedBy { get; private set; }

    /// <summary>Gets the current vacancy status.</summary>
    public VacancyStatus Status { get; private set; }

    /// <summary>Gets the UTC timestamp when the vacancy was closed, if closed.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Gets the manager identifier who closed the vacancy, if closed.</summary>
    public Guid? ClosedBy { get; private set; }

    /// <summary>Gets the created assignment identifier when <see cref="Status"/> is <see cref="VacancyStatus.Filled"/>.</summary>
    public Guid? FilledAssignmentId { get; private set; }

    private ShiftVacancy()
    {
    }

    /// <summary>
    /// Creates an open vacancy snapshot from a shift assignment that is being removed.
    /// </summary>
    /// <param name="assignment">The removed shift assignment.</param>
    /// <param name="shiftName">The shift name to snapshot.</param>
    /// <param name="reason">Why the shift became vacant.</param>
    /// <param name="leaveRequestId">The originating leave request identifier, if any.</param>
    /// <param name="by">The manager identifier recording the vacancy.</param>
    /// <param name="now">The current timestamp.</param>
    /// <returns>An open <see cref="ShiftVacancy"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="assignment"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="by"/> is empty or <paramref name="shiftName"/> exceeds 100 characters.</exception>
    public static ShiftVacancy FromAssignment(
        ShiftAssignment assignment,
        string shiftName,
        VacancyReason reason,
        Guid? leaveRequestId,
        Guid by,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        if (by == Guid.Empty)
        {
            throw new ArgumentException("Creator user ID is required.", nameof(by));
        }

        var trimmedShiftName = (shiftName ?? string.Empty).Trim();
        if (trimmedShiftName.Length > ShiftNameMaxLength)
        {
            throw new ArgumentException($"Shift name cannot exceed {ShiftNameMaxLength} characters.", nameof(shiftName));
        }

        return new ShiftVacancy
        {
            Id = Guid.NewGuid(),
            ParkingLotId = assignment.ParkingLotId,
            ShiftId = assignment.ShiftId,
            ShiftName = trimmedShiftName,
            WorkDate = assignment.WorkDate,
            PositionId = assignment.PositionId,
            PositionName = assignment.PositionName,
            StartsAt = assignment.StartsAt,
            EndsAt = assignment.EndsAt,
            FormerStaffUserId = assignment.StaffUserId,
            Reason = reason,
            LeaveRequestId = leaveRequestId,
            CreatedAt = now.ToUniversalTime(),
            CreatedBy = by,
            Status = VacancyStatus.Open
        };
    }

    /// <summary>
    /// Marks the vacancy as filled by a newly created shift assignment.
    /// </summary>
    /// <param name="assignmentId">The new assignment identifier.</param>
    /// <param name="by">The manager identifier.</param>
    /// <param name="now">The current timestamp.</param>
    /// <exception cref="InvalidOperationException">The vacancy is not open.</exception>
    /// <exception cref="ArgumentException">The assignment or manager identifier is empty.</exception>
    public void Fill(Guid assignmentId, Guid by, DateTimeOffset now)
    {
        if (Status != VacancyStatus.Open)
        {
            throw new InvalidOperationException("Only an open vacancy can be filled.");
        }

        if (assignmentId == Guid.Empty)
        {
            throw new ArgumentException("Assignment ID is required.", nameof(assignmentId));
        }

        if (by == Guid.Empty)
        {
            throw new ArgumentException("Manager user ID is required.", nameof(by));
        }

        Status = VacancyStatus.Filled;
        FilledAssignmentId = assignmentId;
        ClosedBy = by;
        ClosedAt = now.ToUniversalTime();
    }

    /// <summary>
    /// Dismisses an open vacancy when no replacement is needed.
    /// </summary>
    /// <param name="by">The manager identifier.</param>
    /// <param name="now">The current timestamp.</param>
    /// <exception cref="InvalidOperationException">The vacancy is not open.</exception>
    /// <exception cref="ArgumentException">The manager identifier is empty.</exception>
    public void Dismiss(Guid by, DateTimeOffset now)
    {
        if (Status != VacancyStatus.Open)
        {
            throw new InvalidOperationException("Only an open vacancy can be dismissed.");
        }

        if (by == Guid.Empty)
        {
            throw new ArgumentException("Manager user ID is required.", nameof(by));
        }

        Status = VacancyStatus.Dismissed;
        ClosedBy = by;
        ClosedAt = now.ToUniversalTime();
    }
}
