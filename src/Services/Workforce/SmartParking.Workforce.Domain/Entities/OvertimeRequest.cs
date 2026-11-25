using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Entities;

/// <summary>
/// A staff member asks to work before or after a scheduled shift. Only approved requests are paid at the overtime
/// rate, and only for the part of the window the person was actually clocked in.
/// </summary>
public class OvertimeRequest
{
    /// <summary>Longest overtime window: half of an 8-hour working day (labour code art. 107).</summary>
    public const int MaxMinutes = 240;

    /// <summary>Furthest the window may start before the shift or end after it.</summary>
    public static readonly TimeSpan MaxDistanceFromShift = TimeSpan.FromHours(4);

    /// <summary>Approved overtime per month (labour code art. 107: 40 hours).</summary>
    public const int MonthlyCapMinutes = 40 * 60;

    /// <summary>Approved overtime per year (labour code art. 107: 200 hours).</summary>
    public const int YearlyCapMinutes = 200 * 60;

    /// <summary>Longest reason or review note.</summary>
    public const int TextMaxLength = 500;

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the shift the overtime extends.</summary>
    public Guid ShiftAssignmentId { get; private set; }

    /// <summary>Gets the staff member.</summary>
    public Guid StaffUserId { get; private set; }

    /// <summary>Gets the lot of the shift.</summary>
    public Guid ParkingLotId { get; private set; }

    /// <summary>Gets the work date of the shift (the month the overtime counts in).</summary>
    public DateOnly WorkDate { get; private set; }

    /// <summary>Gets the start of the overtime window.</summary>
    public DateTimeOffset StartsAt { get; private set; }

    /// <summary>Gets the end of the overtime window.</summary>
    public DateTimeOffset EndsAt { get; private set; }

    /// <summary>Gets the requested length in minutes.</summary>
    public int Minutes { get; private set; }

    /// <summary>Gets why the overtime is needed.</summary>
    public string Reason { get; private set; } = string.Empty;

    /// <summary>Gets the review state.</summary>
    public OvertimeStatus Status { get; private set; }

    /// <summary>Gets the reviewing manager.</summary>
    public Guid? ReviewedBy { get; private set; }

    /// <summary>Gets when it was reviewed.</summary>
    public DateTimeOffset? ReviewedAt { get; private set; }

    /// <summary>Gets the reviewer's note.</summary>
    public string? ReviewNote { get; private set; }

    /// <summary>Gets when it was sent.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    private OvertimeRequest()
    {
    }

    /// <summary>
    /// Creates a pending request for a window right before or after the shift.
    /// </summary>
    /// <param name="assignment">The shift.</param>
    /// <param name="startsAt">Start of the window.</param>
    /// <param name="endsAt">End of the window.</param>
    /// <param name="reason">Why, 5 to 500 characters.</param>
    /// <param name="createdAt">When it is sent.</param>
    /// <returns>The pending request.</returns>
    /// <exception cref="ArgumentException">The window overlaps the shift, is too long or too far from it.</exception>
    public static OvertimeRequest Create(ShiftAssignment assignment, DateTimeOffset startsAt, DateTimeOffset endsAt, string reason, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        startsAt = startsAt.ToUniversalTime();
        endsAt = endsAt.ToUniversalTime();
        var minutes = (int)(endsAt - startsAt).TotalMinutes;
        if (minutes <= 0 || minutes > MaxMinutes)
        {
            throw new ArgumentException("Overtime must last between 1 minute and 4 hours.", nameof(endsAt));
        }

        var before = endsAt <= assignment.StartsAt && startsAt >= assignment.StartsAt - MaxDistanceFromShift;
        var after = startsAt >= assignment.EndsAt && endsAt <= assignment.EndsAt + MaxDistanceFromShift;
        if (!before && !after)
        {
            throw new ArgumentException("Overtime must be right before or after the shift, within 4 hours of it.", nameof(startsAt));
        }

        reason = (reason ?? string.Empty).Trim();
        if (reason.Length is < 5 or > TextMaxLength)
        {
            throw new ArgumentException("Reason must contain 5 to 500 characters.", nameof(reason));
        }

        return new OvertimeRequest
        {
            Id = Guid.NewGuid(),
            ShiftAssignmentId = assignment.Id,
            StaffUserId = assignment.StaffUserId,
            ParkingLotId = assignment.ParkingLotId,
            WorkDate = assignment.WorkDate,
            StartsAt = startsAt,
            EndsAt = endsAt,
            Minutes = minutes,
            Reason = reason,
            Status = OvertimeStatus.Pending,
            CreatedAt = createdAt.ToUniversalTime()
        };
    }

    /// <summary>
    /// Approves the request.
    /// </summary>
    /// <param name="by">The manager.</param>
    /// <param name="at">When.</param>
    /// <param name="note">Optional note.</param>
    /// <exception cref="InvalidOperationException">The request was already reviewed.</exception>
    public void Approve(Guid by, DateTimeOffset at, string? note) => Review(OvertimeStatus.Approved, by, at, note);

    /// <summary>
    /// Rejects the request.
    /// </summary>
    /// <param name="by">The manager.</param>
    /// <param name="at">When.</param>
    /// <param name="note">Why it is rejected.</param>
    /// <exception cref="InvalidOperationException">The request was already reviewed.</exception>
    public void Reject(Guid by, DateTimeOffset at, string note) => Review(OvertimeStatus.Rejected, by, at, note);

    /// <summary>
    /// Minutes of the window the person was actually clocked in.
    /// </summary>
    /// <param name="clockIn">Clock-in of the shift.</param>
    /// <param name="clockOut">Clock-out of the shift.</param>
    /// <returns>The window cut to the clocked time.</returns>
    public (DateTimeOffset From, DateTimeOffset To) WorkedWindow(DateTimeOffset clockIn, DateTimeOffset clockOut)
    {
        var from = clockIn > StartsAt ? clockIn : StartsAt;
        var to = clockOut < EndsAt ? clockOut : EndsAt;
        return (from, to < from ? from : to);
    }

    /// <summary>
    /// Records the review.
    /// </summary>
    /// <param name="status">The outcome.</param>
    /// <param name="by">The manager.</param>
    /// <param name="at">When.</param>
    /// <param name="note">The note.</param>
    private void Review(OvertimeStatus status, Guid by, DateTimeOffset at, string? note)
    {
        if (Status != OvertimeStatus.Pending)
        {
            throw new InvalidOperationException("The overtime request was already reviewed.");
        }

        Status = status;
        ReviewedBy = by;
        ReviewedAt = at.ToUniversalTime();
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}
