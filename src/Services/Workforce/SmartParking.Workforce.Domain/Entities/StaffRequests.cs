namespace SmartParking.Workforce.Domain.Entities;

/// <summary>Kind of leave (labour code art. 113, 115).</summary>
public enum LeaveType
{
    /// <summary>Paid annual leave, taken from the yearly allowance.</summary>
    Annual = 0,

    /// <summary>Own marriage: up to 3 paid days.</summary>
    Marriage = 1,

    /// <summary>Marriage of a child: 1 paid day.</summary>
    ChildMarriage = 2,

    /// <summary>Death of a parent, spouse or child: up to 3 paid days.</summary>
    Bereavement = 3,

    /// <summary>Sick leave: not paid by the employer (social insurance pays it).</summary>
    Sick = 4,

    /// <summary>Unpaid leave.</summary>
    Unpaid = 5
}

/// <summary>Review state of a staff request (leave, shift swap).</summary>
public enum RequestStatus
{
    /// <summary>Waiting (for the colleague, then the manager).</summary>
    Pending = 0,

    /// <summary>The colleague accepted the swap; waiting for the manager.</summary>
    Accepted = 1,

    /// <summary>Approved by the manager.</summary>
    Approved = 2,

    /// <summary>Rejected by the manager.</summary>
    Rejected = 3,

    /// <summary>The colleague declined the swap.</summary>
    Declined = 4,

    /// <summary>Withdrawn by the requester.</summary>
    Cancelled = 5
}

/// <summary>A staff member asks for days off. Approved paid leave counts as paid days on the payslip.</summary>
public class LeaveRequest
{
    /// <summary>Longest request.</summary>
    public const int MaxDays = 31;

    /// <summary>Longest reason or note.</summary>
    public const int TextMaxLength = 500;

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the staff member.</summary>
    public Guid StaffUserId { get; private set; }

    /// <summary>Gets the lot whose manager reviews it.</summary>
    public Guid ParkingLotId { get; private set; }

    /// <summary>Gets the kind of leave.</summary>
    public LeaveType Type { get; private set; }

    /// <summary>Gets the first day off.</summary>
    public DateOnly FromDate { get; private set; }

    /// <summary>Gets the last day off.</summary>
    public DateOnly ToDate { get; private set; }

    /// <summary>Gets the working days the leave covers (rest days and holidays excluded).</summary>
    public decimal Days { get; private set; }

    /// <summary>Gets why.</summary>
    public string Reason { get; private set; } = string.Empty;

    /// <summary>Gets the review state.</summary>
    public RequestStatus Status { get; private set; }

    /// <summary>Gets the reviewing manager.</summary>
    public Guid? ReviewedBy { get; private set; }

    /// <summary>Gets when it was reviewed.</summary>
    public DateTimeOffset? ReviewedAt { get; private set; }

    /// <summary>Gets the reviewer's note.</summary>
    public string? ReviewNote { get; private set; }

    /// <summary>Gets when it was sent.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    private LeaveRequest()
    {
    }

    /// <summary>Gets whether the employer pays the days.</summary>
    public bool IsPaid => Type is LeaveType.Annual or LeaveType.Marriage or LeaveType.ChildMarriage or LeaveType.Bereavement;

    /// <summary>
    /// The most paid days a kind of personal leave allows (labour code art. 115); null when not limited per request.
    /// </summary>
    /// <param name="type">The kind of leave.</param>
    /// <returns>The limit, or null.</returns>
    public static int? PaidDayLimit(LeaveType type) => type switch
    {
        LeaveType.Marriage => 3,
        LeaveType.ChildMarriage => 1,
        LeaveType.Bereavement => 3,
        _ => null
    };

    /// <summary>
    /// Creates a pending request.
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="parkingLotId">The lot of the staff member.</param>
    /// <param name="type">The kind of leave.</param>
    /// <param name="fromDate">First day off.</param>
    /// <param name="toDate">Last day off.</param>
    /// <param name="days">Working days covered, more than zero.</param>
    /// <param name="reason">Why, 5 to 500 characters.</param>
    /// <param name="createdAt">When it is sent.</param>
    /// <returns>The pending request.</returns>
    /// <exception cref="ArgumentException">A value is out of range.</exception>
    public static LeaveRequest Create(
        Guid staffUserId,
        Guid parkingLotId,
        LeaveType type,
        DateOnly fromDate,
        DateOnly toDate,
        decimal days,
        string reason,
        DateTimeOffset createdAt)
    {
        if (staffUserId == Guid.Empty || parkingLotId == Guid.Empty)
        {
            throw new ArgumentException("Staff member and lot are required.", nameof(staffUserId));
        }

        if (toDate < fromDate || toDate.DayNumber - fromDate.DayNumber + 1 > MaxDays)
        {
            throw new ArgumentException("Leave must last 1 to 31 calendar days.", nameof(toDate));
        }

        if (days <= 0)
        {
            throw new ArgumentException("Leave must cover at least one working day.", nameof(days));
        }

        if (PaidDayLimit(type) is { } limit && days > limit)
        {
            throw new ArgumentException($"This kind of leave allows at most {limit} paid days.", nameof(days));
        }

        reason = (reason ?? string.Empty).Trim();
        if (reason.Length is < 5 or > TextMaxLength)
        {
            throw new ArgumentException("Reason must contain 5 to 500 characters.", nameof(reason));
        }

        return new LeaveRequest
        {
            Id = Guid.NewGuid(),
            StaffUserId = staffUserId,
            ParkingLotId = parkingLotId,
            Type = type,
            FromDate = fromDate,
            ToDate = toDate,
            Days = days,
            Reason = reason,
            Status = RequestStatus.Pending,
            CreatedAt = createdAt.ToUniversalTime()
        };
    }

    /// <summary>
    /// Approves the request.
    /// </summary>
    /// <param name="by">The manager.</param>
    /// <param name="at">When.</param>
    /// <param name="note">Optional note.</param>
    public void Approve(Guid by, DateTimeOffset at, string? note) => Review(RequestStatus.Approved, by, at, note);

    /// <summary>
    /// Rejects the request.
    /// </summary>
    /// <param name="by">The manager.</param>
    /// <param name="at">When.</param>
    /// <param name="note">Why.</param>
    public void Reject(Guid by, DateTimeOffset at, string note) => Review(RequestStatus.Rejected, by, at, note);

    /// <summary>
    /// Withdraws a request that is still pending.
    /// </summary>
    /// <param name="at">When.</param>
    /// <exception cref="InvalidOperationException">The request was already reviewed.</exception>
    public void Cancel(DateTimeOffset at)
    {
        EnsurePending();
        Status = RequestStatus.Cancelled;
        ReviewedAt = at.ToUniversalTime();
    }

    /// <summary>
    /// Records the review.
    /// </summary>
    /// <param name="status">The outcome.</param>
    /// <param name="by">The manager.</param>
    /// <param name="at">When.</param>
    /// <param name="note">The note.</param>
    private void Review(RequestStatus status, Guid by, DateTimeOffset at, string? note)
    {
        EnsurePending();
        Status = status;
        ReviewedBy = by;
        ReviewedAt = at.ToUniversalTime();
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    /// <summary>
    /// Throws unless the request is pending.
    /// </summary>
    /// <exception cref="InvalidOperationException">The request was already reviewed or withdrawn.</exception>
    private void EnsurePending()
    {
        if (Status != RequestStatus.Pending)
        {
            throw new InvalidOperationException("The leave request was already reviewed.");
        }
    }
}

/// <summary>
/// A staff member offers their shift to a colleague, optionally taking one of the colleague's shifts in return. The
/// colleague accepts first, then the lot manager approves and the shifts change hands.
/// </summary>
public class ShiftSwapRequest
{
    /// <summary>Longest message or note.</summary>
    public const int TextMaxLength = 500;

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the lot of both shifts.</summary>
    public Guid ParkingLotId { get; private set; }

    /// <summary>Gets who offers their shift.</summary>
    public Guid RequesterId { get; private set; }

    /// <summary>Gets the shift offered.</summary>
    public Guid RequesterAssignmentId { get; private set; }

    /// <summary>Gets the colleague asked.</summary>
    public Guid ColleagueId { get; private set; }

    /// <summary>Gets the colleague's shift taken in return; null when the shift is just handed over.</summary>
    public Guid? ColleagueAssignmentId { get; private set; }

    /// <summary>Gets the requester's message.</summary>
    public string Message { get; private set; } = string.Empty;

    /// <summary>Gets the state.</summary>
    public RequestStatus Status { get; private set; }

    /// <summary>Gets when the colleague answered.</summary>
    public DateTimeOffset? AnsweredAt { get; private set; }

    /// <summary>Gets the reviewing manager.</summary>
    public Guid? ReviewedBy { get; private set; }

    /// <summary>Gets when the manager reviewed it.</summary>
    public DateTimeOffset? ReviewedAt { get; private set; }

    /// <summary>Gets the manager's note.</summary>
    public string? ReviewNote { get; private set; }

    /// <summary>Gets when it was sent.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    private ShiftSwapRequest()
    {
    }

    /// <summary>
    /// Creates a request waiting for the colleague.
    /// </summary>
    /// <param name="offered">The requester's shift.</param>
    /// <param name="colleagueId">The colleague asked.</param>
    /// <param name="wanted">The colleague's shift taken in return; null to just hand over.</param>
    /// <param name="message">A message, up to 500 characters.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The request.</returns>
    /// <exception cref="ArgumentException">The shifts are not of two different people of one lot, or one has started.</exception>
    public static ShiftSwapRequest Create(ShiftAssignment offered, Guid colleagueId, ShiftAssignment? wanted, string? message, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(offered);
        if (colleagueId == Guid.Empty || colleagueId == offered.StaffUserId)
        {
            throw new ArgumentException("Choose a colleague other than yourself.", nameof(colleagueId));
        }

        if (wanted != null && (wanted.StaffUserId != colleagueId || wanted.ParkingLotId != offered.ParkingLotId))
        {
            throw new ArgumentException("The shift taken in return must be the colleague's, at the same lot.", nameof(wanted));
        }

        if (now >= offered.StartsAt || (wanted != null && now >= wanted.StartsAt))
        {
            throw new ArgumentException("Only shifts that have not started can be swapped.", nameof(offered));
        }

        message = (message ?? string.Empty).Trim();
        if (message.Length > TextMaxLength)
        {
            throw new ArgumentException("Message must contain at most 500 characters.", nameof(message));
        }

        return new ShiftSwapRequest
        {
            Id = Guid.NewGuid(),
            ParkingLotId = offered.ParkingLotId,
            RequesterId = offered.StaffUserId,
            RequesterAssignmentId = offered.Id,
            ColleagueId = colleagueId,
            ColleagueAssignmentId = wanted?.Id,
            Message = message,
            Status = RequestStatus.Pending,
            CreatedAt = now.ToUniversalTime()
        };
    }

    /// <summary>
    /// The colleague answers.
    /// </summary>
    /// <param name="accept">True to accept, false to decline.</param>
    /// <param name="at">When.</param>
    /// <exception cref="InvalidOperationException">The request is not waiting for the colleague.</exception>
    public void Answer(bool accept, DateTimeOffset at)
    {
        Expect(RequestStatus.Pending);
        Status = accept ? RequestStatus.Accepted : RequestStatus.Declined;
        AnsweredAt = at.ToUniversalTime();
    }

    /// <summary>
    /// The requester withdraws the request before the manager decides.
    /// </summary>
    /// <param name="at">When.</param>
    /// <exception cref="InvalidOperationException">The manager already decided or the colleague declined.</exception>
    public void Cancel(DateTimeOffset at)
    {
        if (Status is not (RequestStatus.Pending or RequestStatus.Accepted))
        {
            throw new InvalidOperationException("The swap request can no longer be withdrawn.");
        }

        Status = RequestStatus.Cancelled;
        ReviewedAt = at.ToUniversalTime();
    }

    /// <summary>
    /// The manager approves an accepted swap (the caller moves the shifts).
    /// </summary>
    /// <param name="by">The manager.</param>
    /// <param name="at">When.</param>
    /// <param name="note">Optional note.</param>
    public void Approve(Guid by, DateTimeOffset at, string? note) => Review(RequestStatus.Approved, by, at, note);

    /// <summary>
    /// The manager rejects an accepted swap.
    /// </summary>
    /// <param name="by">The manager.</param>
    /// <param name="at">When.</param>
    /// <param name="note">Why.</param>
    public void Reject(Guid by, DateTimeOffset at, string note) => Review(RequestStatus.Rejected, by, at, note);

    /// <summary>
    /// Records the manager's decision.
    /// </summary>
    /// <param name="status">The outcome.</param>
    /// <param name="by">The manager.</param>
    /// <param name="at">When.</param>
    /// <param name="note">The note.</param>
    private void Review(RequestStatus status, Guid by, DateTimeOffset at, string? note)
    {
        Expect(RequestStatus.Accepted);
        Status = status;
        ReviewedBy = by;
        ReviewedAt = at.ToUniversalTime();
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    /// <summary>
    /// Throws unless the request is in the expected state.
    /// </summary>
    /// <param name="status">The expected state.</param>
    /// <exception cref="InvalidOperationException">The request is in another state.</exception>
    private void Expect(RequestStatus status)
    {
        if (Status != status)
        {
            throw new InvalidOperationException($"The swap request must be {status}.");
        }
    }
}
