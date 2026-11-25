using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Features.Payroll;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Requests;

// ── DTOs ────────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>An overtime request.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="AssignmentId">The shift it extends.</param>
/// <param name="StaffUserId">The staff member.</param>
/// <param name="StaffName">Their name.</param>
/// <param name="WorkDate">Work date of the shift.</param>
/// <param name="StartsAt">Start of the window.</param>
/// <param name="EndsAt">End of the window.</param>
/// <param name="Minutes">Requested minutes.</param>
/// <param name="Reason">Why.</param>
/// <param name="Status">Review state.</param>
/// <param name="ReviewNote">Manager's note.</param>
/// <param name="CreatedAt">When sent.</param>
public sealed record OvertimeDto(Guid Id, Guid AssignmentId, Guid StaffUserId, string? StaffName, string WorkDate, DateTimeOffset StartsAt,
    DateTimeOffset EndsAt, int Minutes, string Reason, string Status, string? ReviewNote, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// Maps a request.
    /// </summary>
    /// <param name="r">The request.</param>
    /// <param name="name">The staff member's name.</param>
    /// <returns>The DTO.</returns>
    public static OvertimeDto From(OvertimeRequest r, string? name = null) => new(r.Id, r.ShiftAssignmentId, r.StaffUserId, name,
        ShiftFormat.Date(r.WorkDate), r.StartsAt, r.EndsAt, r.Minutes, r.Reason, r.Status.ToString(), r.ReviewNote, r.CreatedAt);
}

/// <summary>A leave request.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="StaffUserId">The staff member.</param>
/// <param name="StaffName">Their name.</param>
/// <param name="Type">Kind of leave.</param>
/// <param name="IsPaid">Whether the employer pays it.</param>
/// <param name="FromDate">First day.</param>
/// <param name="ToDate">Last day.</param>
/// <param name="Days">Working days covered.</param>
/// <param name="Reason">Why.</param>
/// <param name="Status">Review state.</param>
/// <param name="ReviewNote">Manager's note.</param>
/// <param name="CreatedAt">When sent.</param>
public sealed record LeaveDto(Guid Id, Guid StaffUserId, string? StaffName, string Type, bool IsPaid, string FromDate, string ToDate, decimal Days,
    string Reason, string Status, string? ReviewNote, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// Maps a request.
    /// </summary>
    /// <param name="r">The request.</param>
    /// <param name="name">The staff member's name.</param>
    /// <returns>The DTO.</returns>
    public static LeaveDto From(LeaveRequest r, string? name = null) => new(r.Id, r.StaffUserId, name, r.Type.ToString(), r.IsPaid,
        ShiftFormat.Date(r.FromDate), ShiftFormat.Date(r.ToDate), r.Days, r.Reason, r.Status.ToString(), r.ReviewNote, r.CreatedAt);
}

/// <summary>A person's annual leave of a year and their requests.</summary>
/// <param name="Year">The year.</param>
/// <param name="Entitlement">Annual leave days of the year.</param>
/// <param name="Used">Approved annual leave days.</param>
/// <param name="Pending">Annual leave days waiting for approval.</param>
/// <param name="Remaining">Days still available.</param>
/// <param name="Requests">All the person's leave requests, newest first.</param>
public sealed record LeaveOverviewDto(int Year, decimal Entitlement, decimal Used, decimal Pending, decimal Remaining, IReadOnlyList<LeaveDto> Requests);

/// <summary>A shift in a swap.</summary>
/// <param name="AssignmentId">The shift.</param>
/// <param name="ShiftName">Shift name.</param>
/// <param name="WorkDate">Work date.</param>
/// <param name="StartsAt">Start.</param>
/// <param name="EndsAt">End.</param>
public sealed record SwapShiftDto(Guid AssignmentId, string ShiftName, string WorkDate, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>A shift swap request.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="RequesterId">Who offers.</param>
/// <param name="RequesterName">Their name.</param>
/// <param name="RequesterShift">The shift offered.</param>
/// <param name="ColleagueId">The colleague asked.</param>
/// <param name="ColleagueName">Their name.</param>
/// <param name="ColleagueShift">The colleague's shift taken in return, if any.</param>
/// <param name="Message">Message.</param>
/// <param name="Status">State.</param>
/// <param name="ReviewNote">Manager's note.</param>
/// <param name="CreatedAt">When sent.</param>
public sealed record SwapDto(Guid Id, Guid RequesterId, string? RequesterName, SwapShiftDto? RequesterShift, Guid ColleagueId, string? ColleagueName,
    SwapShiftDto? ColleagueShift, string Message, string Status, string? ReviewNote, DateTimeOffset CreatedAt);

/// <summary>A shift that an open leave request would remove if approved.</summary>
/// <param name="AssignmentId">The shift assignment identifier.</param>
/// <param name="ShiftId">The shift template identifier.</param>
/// <param name="ShiftName">The shift name.</param>
/// <param name="WorkDate">The Vietnam work date formatted as yyyy-MM-dd.</param>
/// <param name="StartsAt">The shift start timestamp.</param>
/// <param name="EndsAt">The shift end timestamp.</param>
/// <param name="PositionName">The assigned duty position name.</param>
public sealed record LeaveImpactDto(
    Guid AssignmentId,
    Guid ShiftId,
    string ShiftName,
    string WorkDate,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string PositionName);

/// <summary>An inline staff replacement to apply to one impacted shift when approving leave.</summary>
/// <param name="AssignmentId">The impacted shift assignment identifier.</param>
/// <param name="StaffUserId">The replacement staff member identifier.</param>
public sealed record LeaveReplacement(Guid AssignmentId, Guid StaffUserId);

/// <summary>Shared lookups of the request handlers.</summary>
internal static class RequestSupport
{
    /// <summary>
    /// Returns the unstarted, not clocked-in shifts at the leave's lot during the leave date range.
    /// Shared by leave impact preview and leave approval so the two can never diverge.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="leave">The leave request.</param>
    /// <param name="now">The current server timestamp.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The affected shift assignments ordered by start time.</returns>
    public static async Task<IReadOnlyList<ShiftAssignment>> GetAffectedShiftsAsync(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendances,
        LeaveRequest leave,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var shifts = (await assignments.GetByStaffAndDateRangeAsync(leave.StaffUserId, leave.FromDate, leave.ToDate, ct))
            .Where(s => s.ParkingLotId == leave.ParkingLotId && s.StartsAt > now)
            .OrderBy(s => s.StartsAt)
            .ToList();
        if (shifts.Count == 0)
        {
            return [];
        }

        var clocked = (await attendances.GetByAssignmentIdsAsync(shifts.Select(s => s.Id).ToList(), ct))
            .Where(a => a.ClockInAt != null)
            .Select(a => a.ShiftAssignmentId)
            .ToHashSet();
        return shifts.Where(s => !clocked.Contains(s.Id)).ToList();
    }
    /// <summary>
    /// Loads a shift owned by the caller.
    /// </summary>
    /// <param name="assignments">Shift assignments.</param>
    /// <param name="assignmentId">The shift.</param>
    /// <param name="staffUserId">The caller.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The shift.</returns>
    /// <exception cref="NotFoundException">No such shift of the caller.</exception>
    public static async Task<ShiftAssignment> OwnShiftAsync(IShiftAssignmentRepository assignments, Guid assignmentId, Guid staffUserId, CancellationToken ct)
    {
        var shift = await assignments.GetByIdAsync(assignmentId, ct);
        return shift != null && shift.StaffUserId == staffUserId
            ? shift
            : throw new NotFoundException(ShiftMessages.ShiftAssignmentNotFoundCode, "assignmentId", ShiftMessages.ShiftAssignmentNotFound);
    }

    /// <summary>
    /// Throws when the attendance of the lot on a date is locked.
    /// </summary>
    /// <param name="locks">Locks.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="date">The date.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="BusinessRuleException">The date is locked.</exception>
    public static async Task EnsureOpenAsync(IAttendancePeriodLockRepository locks, Guid lotId, DateOnly date, CancellationToken ct)
    {
        if (await locks.IsLockedAsync(lotId, date, ct))
        {
            throw new BusinessRuleException(ShiftMessages.AttendancePeriodLocked, ShiftMessages.AttendancePeriodLockedCode);
        }
    }

    /// <summary>
    /// Names of some people (empty when Identity is down).
    /// </summary>
    /// <param name="directory">Directory.</param>
    /// <param name="ids">The people.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Name by id.</returns>
    public static async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IStaffDirectory directory, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return list.Count == 0
            ? new Dictionary<Guid, string>()
            : (await directory.GetByIdsAsync(list, ct)).Found.ToDictionary(x => x.Key, x => x.Value.FullName);
    }

    /// <summary>
    /// Throws the team's 400 error for a request already decided.
    /// </summary>
    /// <param name="action">The domain call.</param>
    /// <exception cref="BusinessRuleException">The request was already reviewed.</exception>
    public static void Decide(Action action)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException)
        {
            throw new BusinessRuleException(PayrollMessages.RequestReviewed, PayrollMessages.RequestReviewedCode);
        }
    }
}

/// <summary>A manager's decision with its note: a rejection needs a reason.</summary>
public abstract class ReviewValidator<T> : AbstractValidator<T>
{
    /// <summary>
    /// Adds the note rule.
    /// </summary>
    /// <param name="approve">Reads the decision.</param>
    /// <param name="note">Reads the note.</param>
    protected void NoteRules(Func<T, bool> approve, System.Linq.Expressions.Expression<Func<T, string?>> note)
    {
        RuleFor(note).NotEmpty().When(x => !approve(x)).WithMessage(PayrollMessages.NoteRequired);
        RuleFor(note).MaximumLength(500);
    }
}

// ── Overtime ────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>A staff member asks to work before or after one of their shifts.</summary>
/// <param name="StaffUserId">The caller.</param>
/// <param name="AssignmentId">The shift.</param>
/// <param name="StartsAt">Start of the window.</param>
/// <param name="EndsAt">End of the window.</param>
/// <param name="Reason">Why.</param>
public sealed record SubmitOvertimeCommand(Guid StaffUserId, Guid AssignmentId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Reason) : IRequest<OvertimeDto>;

/// <summary>Validates <see cref="SubmitOvertimeCommand"/>.</summary>
public sealed class SubmitOvertimeValidator : AbstractValidator<SubmitOvertimeCommand>
{
    /// <summary>Initializes the rules.</summary>
    public SubmitOvertimeValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().Must(r => r.Trim().Length is >= 5 and <= 500).WithMessage("Lý do từ 5 đến 500 ký tự.");
    }
}

/// <summary>Handles <see cref="SubmitOvertimeCommand"/>.</summary>
/// <param name="assignments">Shifts.</param>
/// <param name="requests">Requests.</param>
/// <param name="locks">Locks.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class SubmitOvertimeHandler(
    IShiftAssignmentRepository assignments,
    IStaffRequestRepository requests,
    IAttendancePeriodLockRepository locks,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IRequestHandler<SubmitOvertimeCommand, OvertimeDto>
{
    /// <summary>
    /// Checks the shift, the window and overlaps, then stores the pending request.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The request.</returns>
    /// <exception cref="BusinessRuleException">The window is invalid, overlaps another request or the date is locked.</exception>
    public async Task<OvertimeDto> Handle(SubmitOvertimeCommand request, CancellationToken cancellationToken)
    {
        var shift = await RequestSupport.OwnShiftAsync(assignments, request.AssignmentId, request.StaffUserId, cancellationToken);
        await RequestSupport.EnsureOpenAsync(locks, shift.ParkingLotId, shift.WorkDate, cancellationToken);
        OvertimeRequest overtime;
        try
        {
            overtime = OvertimeRequest.Create(shift, request.StartsAt, request.EndsAt, request.Reason, time.GetUtcNow());
        }
        catch (ArgumentException)
        {
            // The window rules need the shift's times, so the entity is where they are checked
            throw new BusinessRuleException(PayrollMessages.OvertimeWindow, PayrollMessages.OvertimeWindowCode);
        }

        var open = await requests.GetOpenOvertimeOfAssignmentAsync(shift.Id, cancellationToken);
        if (open.Any(o => ShiftClock.Overlaps(o.StartsAt, o.EndsAt, overtime.StartsAt, overtime.EndsAt)))
        {
            throw new BusinessRuleException(PayrollMessages.OvertimeOverlap, PayrollMessages.OvertimeOverlapCode);
        }

        requests.Add(overtime);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return OvertimeDto.From(overtime);
    }
}

/// <summary>Lists the caller's overtime requests.</summary>
/// <param name="StaffUserId">The caller.</param>
public sealed record GetMyOvertimeQuery(Guid StaffUserId) : IRequest<IReadOnlyList<OvertimeDto>>;

/// <summary>Handles <see cref="GetMyOvertimeQuery"/>.</summary>
/// <param name="requests">Requests.</param>
public sealed class GetMyOvertimeHandler(IStaffRequestRepository requests) : IRequestHandler<GetMyOvertimeQuery, IReadOnlyList<OvertimeDto>>
{
    /// <summary>
    /// Lists the requests, newest first.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requests.</returns>
    public async Task<IReadOnlyList<OvertimeDto>> Handle(GetMyOvertimeQuery request, CancellationToken cancellationToken) =>
        (await requests.GetOvertimeOfStaffAsync(request.StaffUserId, cancellationToken)).Select(r => OvertimeDto.From(r)).ToList();
}

/// <summary>Lists a lot's overtime requests.</summary>
/// <param name="LotId">The lot.</param>
/// <param name="Status">Only this state.</param>
public sealed record GetLotOvertimeQuery(Guid LotId, OvertimeStatus? Status) : IRequest<IReadOnlyList<OvertimeDto>>;

/// <summary>Handles <see cref="GetLotOvertimeQuery"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="directory">Names.</param>
public sealed class GetLotOvertimeHandler(IStaffRequestRepository requests, IStaffDirectory directory) : IRequestHandler<GetLotOvertimeQuery, IReadOnlyList<OvertimeDto>>
{
    /// <summary>
    /// Lists the requests with names, newest first.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requests.</returns>
    public async Task<IReadOnlyList<OvertimeDto>> Handle(GetLotOvertimeQuery request, CancellationToken cancellationToken)
    {
        var list = await requests.GetOvertimeByLotAsync(request.LotId, request.Status, cancellationToken);
        var names = await RequestSupport.NamesAsync(directory, list.Select(r => r.StaffUserId), cancellationToken);
        return list.Select(r => OvertimeDto.From(r, names.GetValueOrDefault(r.StaffUserId))).ToList();
    }
}

/// <summary>The lot manager approves or rejects an overtime request.</summary>
/// <param name="LotId">The lot.</param>
/// <param name="RequestId">The request.</param>
/// <param name="Approve">True to approve.</param>
/// <param name="ManagerId">The manager.</param>
/// <param name="Note">Note (required to reject).</param>
public sealed record ReviewOvertimeCommand(Guid LotId, Guid RequestId, bool Approve, Guid ManagerId, string? Note) : IRequest<OvertimeDto>;

/// <summary>Validates <see cref="ReviewOvertimeCommand"/>.</summary>
public sealed class ReviewOvertimeValidator : ReviewValidator<ReviewOvertimeCommand>
{
    /// <summary>Initializes the rules.</summary>
    public ReviewOvertimeValidator()
    {
        NoteRules(x => x.Approve, x => x.Note);
    }
}

/// <summary>Handles <see cref="ReviewOvertimeCommand"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="locks">Locks.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class ReviewOvertimeHandler(IStaffRequestRepository requests, IAttendancePeriodLockRepository locks, IUnitOfWork unitOfWork, TimeProvider time)
    : IRequestHandler<ReviewOvertimeCommand, OvertimeDto>
{
    /// <summary>
    /// Approval checks the legal caps (40 h a month, 200 h a year of approved overtime).
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The request.</returns>
    /// <exception cref="NotFoundException">No such request at the lot.</exception>
    /// <exception cref="BusinessRuleException">Over a cap, the date is locked, or already reviewed.</exception>
    public async Task<OvertimeDto> Handle(ReviewOvertimeCommand request, CancellationToken cancellationToken)
    {
        var overtime = await requests.GetOvertimeAsync(request.RequestId, cancellationToken);
        if (overtime == null || overtime.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(PayrollMessages.OvertimeNotFoundCode, "requestId", PayrollMessages.OvertimeNotFound);
        }

        await RequestSupport.EnsureOpenAsync(locks, overtime.ParkingLotId, overtime.WorkDate, cancellationToken);
        var now = time.GetUtcNow();
        if (request.Approve && overtime.Status == OvertimeStatus.Pending)
        {
            var monthStart = new DateOnly(overtime.WorkDate.Year, overtime.WorkDate.Month, 1);
            var month = await requests.GetApprovedOvertimeMinutesAsync(overtime.StaffUserId, monthStart, monthStart.AddMonths(1).AddDays(-1), cancellationToken);
            var year = await requests.GetApprovedOvertimeMinutesAsync(overtime.StaffUserId, new DateOnly(overtime.WorkDate.Year, 1, 1),
                new DateOnly(overtime.WorkDate.Year, 12, 31), cancellationToken);
            if (month + overtime.Minutes > OvertimeRequest.MonthlyCapMinutes || year + overtime.Minutes > OvertimeRequest.YearlyCapMinutes)
            {
                throw new BusinessRuleException(PayrollMessages.OvertimeCap, PayrollMessages.OvertimeCapCode);
            }
        }

        RequestSupport.Decide(() =>
        {
            if (request.Approve)
            {
                overtime.Approve(request.ManagerId, now, request.Note);
            }
            else
            {
                overtime.Reject(request.ManagerId, now, request.Note!);
            }
        });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return OvertimeDto.From(overtime);
    }
}

// ── Leave ───────────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>A staff member asks for days off at the lot they work at.</summary>
/// <param name="StaffUserId">The caller.</param>
/// <param name="Type">Kind of leave.</param>
/// <param name="FromDate">First day.</param>
/// <param name="ToDate">Last day.</param>
/// <param name="Reason">Why.</param>
public sealed record SubmitLeaveCommand(Guid StaffUserId, LeaveType Type, DateOnly FromDate, DateOnly ToDate, string Reason) : IRequest<LeaveDto>;

/// <summary>Validates <see cref="SubmitLeaveCommand"/>.</summary>
public sealed class SubmitLeaveValidator : AbstractValidator<SubmitLeaveCommand>
{
    /// <summary>Initializes the rules.</summary>
    public SubmitLeaveValidator()
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.ToDate).GreaterThanOrEqualTo(x => x.FromDate).WithMessage("Ngày kết thúc phải sau ngày bắt đầu.");
        RuleFor(x => x).Must(x => x.ToDate.DayNumber - x.FromDate.DayNumber < LeaveRequest.MaxDays && x.FromDate.Year == x.ToDate.Year)
            .OverridePropertyName("toDate").WithMessage("Một đơn nghỉ tối đa 31 ngày và trong cùng một năm.");
        RuleFor(x => x.Reason).NotEmpty().Must(r => r.Trim().Length is >= 5 and <= 500).WithMessage("Lý do từ 5 đến 500 ký tự.");
    }
}

/// <summary>Handles <see cref="SubmitLeaveCommand"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="payroll">Payroll storage (holidays, lot settings, annual leave).</param>
/// <param name="lots">Parking service (the caller's lot).</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class SubmitLeaveHandler(
    IStaffRequestRepository requests,
    IPayrollRepository payroll,
    IParkingLotGateway lots,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IRequestHandler<SubmitLeaveCommand, LeaveDto>
{
    /// <summary>
    /// Counts the working days, checks overlaps, the legal limits and the annual leave left, then stores it.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The request.</returns>
    /// <exception cref="BusinessRuleException">Not on duty, no working day, overlap, over a limit or the balance.</exception>
    public async Task<LeaveDto> Handle(SubmitLeaveCommand request, CancellationToken cancellationToken)
    {
        var duty = await lots.GetActiveByStaffIdAsync(request.StaffUserId, cancellationToken)
            ?? throw new ForbiddenException(ShiftMessages.StaffNotOnDuty, ShiftMessages.StaffNotOnDutyCode);
        var days = await LeaveDays.CountAsync(payroll, duty.ParkingLotId, request.FromDate, request.ToDate, cancellationToken);
        if (days == 0)
        {
            throw new BusinessRuleException(PayrollMessages.LeaveNoWorkingDay, PayrollMessages.LeaveNoWorkingDayCode);
        }

        if ((await requests.GetOpenLeaveOverlappingAsync(request.StaffUserId, request.FromDate, request.ToDate, cancellationToken)).Count > 0)
        {
            throw new BusinessRuleException(PayrollMessages.LeaveOverlap, PayrollMessages.LeaveOverlapCode);
        }

        if (LeaveRequest.PaidDayLimit(request.Type) is { } limit && days > limit)
        {
            throw new BusinessRuleException(PayrollMessages.LeaveLimit, PayrollMessages.LeaveLimitCode);
        }

        if (request.Type == LeaveType.Annual)
        {
            var balance = await LeaveDays.BalanceAsync(payroll, requests, request.StaffUserId, request.FromDate.Year, cancellationToken);
            if (days > balance.Remaining)
            {
                throw new BusinessRuleException(PayrollMessages.LeaveBalance, PayrollMessages.LeaveBalanceCode);
            }
        }

        var leave = LeaveRequest.Create(request.StaffUserId, duty.ParkingLotId, request.Type, request.FromDate, request.ToDate, days, request.Reason, time.GetUtcNow());
        requests.Add(leave);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return LeaveDto.From(leave);
    }
}

/// <summary>Working days and annual leave balance.</summary>
internal static class LeaveDays
{
    /// <summary>
    /// Working days of a range at a lot (its weekly rest day and holidays excluded).
    /// </summary>
    /// <param name="payroll">Payroll storage.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="from">First day.</param>
    /// <param name="to">Last day.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The days.</returns>
    public static async Task<int> CountAsync(IPayrollRepository payroll, Guid lotId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var rest = (await payroll.GetLotSettingAsync(lotId, ct))?.WeeklyRestDay ?? DayOfWeek.Sunday;
        var holidays = (await payroll.GetHolidaysAsync(from, to, lotId, ct)).Select(h => h.Date).ToHashSet();
        return PayrollRunner.WorkingDays(from, to, rest, holidays);
    }

    /// <summary>
    /// A person's annual leave of a year: entitlement (12 days without a profile), approved and pending days.
    /// </summary>
    /// <param name="payroll">Payroll storage.</param>
    /// <param name="requests">Requests.</param>
    /// <param name="staffUserId">The person.</param>
    /// <param name="year">The year.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The balance.</returns>
    public static async Task<(decimal Entitlement, decimal Used, decimal Pending, decimal Remaining)> BalanceAsync(
        IPayrollRepository payroll, IStaffRequestRepository requests, Guid staffUserId, int year, CancellationToken ct)
    {
        var entitlement = (await payroll.GetProfileAsync(staffUserId, ct))?.AnnualLeaveDays(year) ?? 12m;
        var annual = (await requests.GetOpenLeaveOverlappingAsync(staffUserId, new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), ct))
            .Where(l => l.Type == LeaveType.Annual).ToList();
        var used = annual.Where(l => l.Status == RequestStatus.Approved).Sum(l => l.Days);
        var pending = annual.Where(l => l.Status == RequestStatus.Pending).Sum(l => l.Days);
        return (entitlement, used, pending, entitlement - used - pending);
    }
}

/// <summary>The caller withdraws a pending leave request.</summary>
/// <param name="StaffUserId">The caller.</param>
/// <param name="RequestId">The request.</param>
public sealed record CancelLeaveCommand(Guid StaffUserId, Guid RequestId) : IRequest<LeaveDto>;

/// <summary>Handles <see cref="CancelLeaveCommand"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class CancelLeaveHandler(IStaffRequestRepository requests, IUnitOfWork unitOfWork, TimeProvider time) : IRequestHandler<CancelLeaveCommand, LeaveDto>
{
    /// <summary>
    /// Withdraws the request.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The request.</returns>
    /// <exception cref="NotFoundException">No such request of the caller.</exception>
    public async Task<LeaveDto> Handle(CancelLeaveCommand request, CancellationToken cancellationToken)
    {
        var leave = await requests.GetLeaveAsync(request.RequestId, cancellationToken);
        if (leave == null || leave.StaffUserId != request.StaffUserId)
        {
            throw new NotFoundException(PayrollMessages.LeaveNotFoundCode, "requestId", PayrollMessages.LeaveNotFound);
        }

        RequestSupport.Decide(() => leave.Cancel(time.GetUtcNow()));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return LeaveDto.From(leave);
    }
}

/// <summary>The caller's annual leave balance of a year and their leave requests.</summary>
/// <param name="StaffUserId">The caller.</param>
/// <param name="Year">The year.</param>
public sealed record GetMyLeaveQuery(Guid StaffUserId, int Year) : IRequest<LeaveOverviewDto>;

/// <summary>Handles <see cref="GetMyLeaveQuery"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="payroll">Payroll storage.</param>
public sealed class GetMyLeaveHandler(IStaffRequestRepository requests, IPayrollRepository payroll) : IRequestHandler<GetMyLeaveQuery, LeaveOverviewDto>
{
    /// <summary>
    /// Gets the balance and the requests.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The overview.</returns>
    public async Task<LeaveOverviewDto> Handle(GetMyLeaveQuery request, CancellationToken cancellationToken)
    {
        var (entitlement, used, pending, remaining) = await LeaveDays.BalanceAsync(payroll, requests, request.StaffUserId, request.Year, cancellationToken);
        var list = await requests.GetLeaveOfStaffAsync(request.StaffUserId, cancellationToken);
        return new LeaveOverviewDto(request.Year, entitlement, used, pending, remaining, list.Select(l => LeaveDto.From(l)).ToList());
    }
}

/// <summary>Validates <see cref="GetMyLeaveQuery"/>.</summary>
public sealed class GetMyLeaveValidator : AbstractValidator<GetMyLeaveQuery>
{
    /// <summary>Initializes the rules.</summary>
    public GetMyLeaveValidator()
    {
        RuleFor(x => x.Year).InclusiveBetween(2000, 2100);
    }
}

/// <summary>Lists a lot's leave requests.</summary>
/// <param name="LotId">The lot.</param>
/// <param name="Status">Only this state.</param>
public sealed record GetLotLeaveQuery(Guid LotId, RequestStatus? Status) : IRequest<IReadOnlyList<LeaveDto>>;

/// <summary>Handles <see cref="GetLotLeaveQuery"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="directory">Names.</param>
public sealed class GetLotLeaveHandler(IStaffRequestRepository requests, IStaffDirectory directory) : IRequestHandler<GetLotLeaveQuery, IReadOnlyList<LeaveDto>>
{
    /// <summary>
    /// Lists the requests with names, newest first.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requests.</returns>
    public async Task<IReadOnlyList<LeaveDto>> Handle(GetLotLeaveQuery request, CancellationToken cancellationToken)
    {
        var list = await requests.GetLeaveByLotAsync(request.LotId, request.Status, cancellationToken);
        var names = await RequestSupport.NamesAsync(directory, list.Select(r => r.StaffUserId), cancellationToken);
        return list.Select(r => LeaveDto.From(r, names.GetValueOrDefault(r.StaffUserId))).ToList();
    }
}

/// <summary>Lists the shifts at the lot that approving a leave request would affect.</summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="RequestId">The leave request identifier.</param>
public sealed record GetLeaveImpactQuery(Guid LotId, Guid RequestId) : IRequest<IReadOnlyList<LeaveImpactDto>>;

/// <summary>Handles <see cref="GetLeaveImpactQuery"/>.</summary>
/// <param name="requests">Staff requests repository.</param>
/// <param name="assignments">Shift assignments repository.</param>
/// <param name="attendances">Attendance repository.</param>
/// <param name="time">Server clock.</param>
public sealed class GetLeaveImpactHandler(
    IStaffRequestRepository requests,
    IShiftAssignmentRepository assignments,
    IAttendanceRepository attendances,
    TimeProvider time) : IRequestHandler<GetLeaveImpactQuery, IReadOnlyList<LeaveImpactDto>>
{
    /// <summary>
    /// Returns the unstarted, not clocked-in shifts at the lot during the leave period.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The impacted shifts.</returns>
    /// <exception cref="NotFoundException">No such leave request at the lot.</exception>
    public async Task<IReadOnlyList<LeaveImpactDto>> Handle(GetLeaveImpactQuery request, CancellationToken cancellationToken)
    {
        var leave = await requests.GetLeaveAsync(request.RequestId, cancellationToken);
        if (leave == null || leave.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(PayrollMessages.LeaveNotFoundCode, "requestId", PayrollMessages.LeaveNotFound);
        }

        var affected = await RequestSupport.GetAffectedShiftsAsync(
            assignments, attendances, leave, time.GetUtcNow(), cancellationToken);
        return affected
            .Select(s => new LeaveImpactDto(
                s.Id,
                s.ShiftId,
                s.Shift?.Name ?? string.Empty,
                ShiftFormat.Date(s.WorkDate),
                s.StartsAt,
                s.EndsAt,
                s.PositionName))
            .ToList();
    }
}

/// <summary>The lot manager approves or rejects a leave request.</summary>
/// <param name="LotId">The lot.</param>
/// <param name="RequestId">The request.</param>
/// <param name="Approve">True to approve.</param>
/// <param name="ManagerId">The manager.</param>
/// <param name="Note">Note (required to reject).</param>
/// <param name="Replacements">Optional replacements to reassign impacted shifts instead of creating vacancies.</param>
public sealed record ReviewLeaveCommand(
    Guid LotId,
    Guid RequestId,
    bool Approve,
    Guid ManagerId,
    string? Note,
    IReadOnlyList<LeaveReplacement>? Replacements = null) : IRequest<LeaveDto>;

/// <summary>Validates <see cref="ReviewLeaveCommand"/>.</summary>
public sealed class ReviewLeaveValidator : ReviewValidator<ReviewLeaveCommand>
{
    /// <summary>Initializes the rules.</summary>
    public ReviewLeaveValidator()
    {
        NoteRules(x => x.Approve, x => x.Note);
        RuleForEach(x => x.Replacements)
            .ChildRules(r =>
            {
                r.RuleFor(x => x.AssignmentId).NotEmpty();
                r.RuleFor(x => x.StaffUserId).NotEmpty();
            })
            .When(x => x.Approve && x.Replacements != null);
    }
}

/// <summary>Handles <see cref="ReviewLeaveCommand"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="assignments">Shifts.</param>
/// <param name="attendances">Attendance (a shift already clocked into is kept).</param>
/// <param name="locks">Locks.</param>
/// <param name="lots">Parking lot gateway (active lot staff).</param>
/// <param name="vacancies">Shift vacancy repository.</param>
/// <param name="replacementLogs">Shift replacement log repository.</param>
/// <param name="notifications">Notification sender.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class ReviewLeaveHandler(
    IStaffRequestRepository requests,
    IShiftAssignmentRepository assignments,
    IAttendanceRepository attendances,
    IAttendancePeriodLockRepository locks,
    IParkingLotGateway lots,
    IShiftVacancyRepository vacancies,
    IShiftReplacementLogRepository replacementLogs,
    INotificationSender notifications,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IRequestHandler<ReviewLeaveCommand, LeaveDto>
{
    private const string LeaveReplacementReason = "Thay ca nghỉ phép";

    /// <summary>
    /// Approving reassigns any impacted shifts included in <see cref="ReviewLeaveCommand.Replacements"/> and removes the
    /// remaining impacted shifts while recording open vacancies. If any replacement is invalid, nothing is saved.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The request.</returns>
    /// <exception cref="NotFoundException">No such request at the lot.</exception>
    /// <exception cref="BusinessRuleException">A leave day is locked, the request was already reviewed, or a replacement is invalid.</exception>
    public async Task<LeaveDto> Handle(ReviewLeaveCommand request, CancellationToken cancellationToken)
    {
        var leave = await requests.GetLeaveAsync(request.RequestId, cancellationToken);
        if (leave == null || leave.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(PayrollMessages.LeaveNotFoundCode, "requestId", PayrollMessages.LeaveNotFound);
        }

        if ((await locks.GetOverlappingAsync(leave.ParkingLotId, leave.FromDate, leave.ToDate, cancellationToken)) != null)
        {
            throw new BusinessRuleException(ShiftMessages.AttendancePeriodLocked, ShiftMessages.AttendancePeriodLockedCode);
        }

        if (leave.Status != RequestStatus.Pending)
        {
            throw new BusinessRuleException(PayrollMessages.RequestReviewed, PayrollMessages.RequestReviewedCode);
        }

        var now = time.GetUtcNow();
        if (!request.Approve)
        {
            RequestSupport.Decide(() => leave.Reject(request.ManagerId, now, request.Note!));
            await unitOfWork.SaveChangesAsync(cancellationToken);

            await notifications.SendAsync(
                new NotificationMessage(
                    leave.StaffUserId,
                    "Shift",
                    "Đơn nghỉ phép bị từ chối",
                    $"Đơn nghỉ {ShiftReplacementSupport.FormatShortDate(leave.FromDate)}-{ShiftReplacementSupport.FormatShortDate(leave.ToDate)} bị từ chối: {leave.ReviewNote}",
                    "/staff/shifts",
                    leave.Id.ToString(),
                    $"workforce-leave-{leave.Id}-rejected",
                    SendEmail: false),
                cancellationToken);

            return LeaveDto.From(leave);
        }

        var affected = await RequestSupport.GetAffectedShiftsAsync(assignments, attendances, leave, now, cancellationToken);
        var replacements = request.Replacements ?? [];
        var affectedById = affected.ToDictionary(s => s.Id);
        var replacedIds = new HashSet<Guid>();
        var planned = new List<(ShiftAssignment Assignment, Guid NewStaffUserId)>(replacements.Count);

        foreach (var item in replacements)
        {
            if (!replacedIds.Add(item.AssignmentId) || !affectedById.TryGetValue(item.AssignmentId, out var target))
            {
                throw new BusinessRuleException(
                    PayrollMessages.LeaveReplacementNotAffected,
                    PayrollMessages.LeaveReplacementNotAffectedCode);
            }

            if (item.StaffUserId == target.StaffUserId)
            {
                throw new BusinessRuleException(ShiftMessages.ShiftSameStaff, ShiftMessages.ShiftSameStaffCode);
            }

            planned.Add((target, item.StaffUserId));
        }

        if (planned.Count > 0)
        {
            var activeStaffIds = (await lots.GetActiveAssignmentsByLotIdAsync(leave.ParkingLotId, cancellationToken))
                .Select(x => x.StaffUserId)
                .ToHashSet();

            foreach (var (target, newStaffId) in planned)
            {
                if (!activeStaffIds.Contains(newStaffId))
                {
                    throw new BusinessRuleException(ShiftMessages.StaffNotOnLot, ShiftMessages.StaffNotOnLotCode);
                }

                var overlapsDb = await assignments.GetByStaffAndTimeRangeAsync(
                    newStaffId, target.StartsAt, target.EndsAt, cancellationToken);
                if (overlapsDb.Any(x => x.Id != target.Id) ||
                    planned.Any(other =>
                        other.NewStaffUserId == newStaffId &&
                        other.Assignment.Id != target.Id &&
                        ShiftClock.Overlaps(other.Assignment.StartsAt, other.Assignment.EndsAt, target.StartsAt, target.EndsAt)))
                {
                    throw new BusinessRuleException(ShiftMessages.ShiftOverlap, ShiftMessages.ShiftOverlapCode);
                }

                var staffLeaves = await requests.GetOpenLeaveOverlappingAsync(
                    newStaffId, target.WorkDate, target.WorkDate, cancellationToken);
                if (staffLeaves.Count > 0)
                {
                    throw new BusinessRuleException(ShiftMessages.ReplacementOnLeave, ShiftMessages.ReplacementOnLeaveCode);
                }
            }

            var changes = planned
                .GroupBy(x => x.NewStaffUserId)
                .Select(g => new ScheduleChange(g.Key, Who: null, g.Select(x => x.Assignment).ToList(), GivingAway: []))
                .ToList();
            await ScheduleGuard.EnsureAllowedAsync(assignments, changes, cancellationToken);
        }

        RequestSupport.Decide(() => leave.Approve(request.ManagerId, now, request.Note));

        var logNotifications = new List<(ShiftAssignment Assignment, ShiftReplacementLog Log)>(planned.Count);
        foreach (var (target, newStaffId) in planned)
        {
            var oldStaffId = target.StaffUserId;
            target.Reassign(newStaffId, request.ManagerId, now);
            var log = ShiftReplacementLog.Create(
                target.Id,
                target.ParkingLotId,
                oldStaffId,
                newStaffId,
                LeaveReplacementReason,
                request.ManagerId,
                now);
            await replacementLogs.AddAsync(log, cancellationToken);
            logNotifications.Add((target, log));
        }

        var createdVacancies = new List<ShiftVacancy>();
        foreach (var shift in affected.Where(s => !replacedIds.Contains(s.Id)))
        {
            createdVacancies.Add(ShiftVacancy.FromAssignment(
                shift,
                shift.Shift?.Name ?? string.Empty,
                VacancyReason.Leave,
                leave.Id,
                request.ManagerId,
                now));
            assignments.Remove(shift);
        }

        if (createdVacancies.Count > 0)
        {
            await vacancies.AddRangeAsync(createdVacancies, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        await notifications.SendAsync(
            new NotificationMessage(
                leave.StaffUserId,
                "Shift",
                "Đơn nghỉ phép đã được duyệt",
                $"Đơn nghỉ {ShiftReplacementSupport.FormatShortDate(leave.FromDate)}-{ShiftReplacementSupport.FormatShortDate(leave.ToDate)} đã được duyệt",
                "/staff/shifts",
                leave.Id.ToString(),
                $"workforce-leave-{leave.Id}-approved",
                SendEmail: false),
            cancellationToken);

        foreach (var (assignment, log) in logNotifications)
        {
            await ShiftReplacementSupport.NotifyAssignedReplacementAsync(
                notifications,
                log.ToStaffUserId,
                assignment.Id,
                assignment.Shift?.Name ?? string.Empty,
                assignment.WorkDate,
                assignment.StartsAt,
                assignment.EndsAt,
                $"workforce-replace-{log.Id}-new",
                cancellationToken);
        }

        return LeaveDto.From(leave);
    }
}

// ── Shift swaps ─────────────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Builds swap views with names and shift times.</summary>
internal static class SwapViews
{
    /// <summary>
    /// Maps swaps.
    /// </summary>
    /// <param name="swaps">The swaps.</param>
    /// <param name="assignments">Shifts.</param>
    /// <param name="directory">Names.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The views.</returns>
    public static async Task<IReadOnlyList<SwapDto>> MapAsync(IReadOnlyList<ShiftSwapRequest> swaps, IShiftAssignmentRepository assignments, IStaffDirectory directory, CancellationToken ct)
    {
        var shiftIds = swaps.Select(s => s.RequesterAssignmentId).Concat(swaps.Where(s => s.ColleagueAssignmentId != null).Select(s => s.ColleagueAssignmentId!.Value)).Distinct().ToList();
        var shifts = (await assignments.GetByIdsAsync(shiftIds, ct)).ToDictionary(s => s.Id);
        var names = await RequestSupport.NamesAsync(directory, swaps.SelectMany(s => new[] { s.RequesterId, s.ColleagueId }), ct);
        return swaps.Select(s => new SwapDto(s.Id, s.RequesterId, names.GetValueOrDefault(s.RequesterId), Shift(shifts, s.RequesterAssignmentId),
            s.ColleagueId, names.GetValueOrDefault(s.ColleagueId), s.ColleagueAssignmentId is { } c ? Shift(shifts, c) : null,
            s.Message, s.Status.ToString(), s.ReviewNote, s.CreatedAt)).ToList();
    }

    /// <summary>
    /// Maps one shift (null when it was deleted since).
    /// </summary>
    /// <param name="shifts">Loaded shifts.</param>
    /// <param name="id">The shift.</param>
    /// <returns>The view, or null.</returns>
    private static SwapShiftDto? Shift(IReadOnlyDictionary<Guid, ShiftAssignment> shifts, Guid id) =>
        shifts.TryGetValue(id, out var a) ? new SwapShiftDto(a.Id, a.Shift.Name, ShiftFormat.Date(a.WorkDate), a.StartsAt, a.EndsAt) : null;

    /// <summary>
    /// Refuses a swap that would leave either person under 12 hours of rest between shifts or over 48 hours a week.
    /// The colleague takes <paramref name="mine"/> and gives <paramref name="theirs"/>; the requester the other way round.
    /// </summary>
    /// <param name="assignments">Shifts.</param>
    /// <param name="directory">Names for the message.</param>
    /// <param name="swap">The swap.</param>
    /// <param name="mine">The requester's shift.</param>
    /// <param name="theirs">The colleague's shift taken in return, or null for a plain hand-over.</param>
    /// <param name="callerId">Who is asking (named "Bạn" in the message), or null for the manager.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the swap is allowed.</returns>
    /// <exception cref="BusinessRuleException">The swap breaks a working-time rule (400).</exception>
    public static async Task EnsureWorkingTimeAsync(IShiftAssignmentRepository assignments, IStaffDirectory directory, ShiftSwapRequest swap,
        ShiftAssignment mine, ShiftAssignment? theirs, Guid? callerId, CancellationToken ct)
    {
        var names = await RequestSupport.NamesAsync(directory, [swap.RequesterId, swap.ColleagueId], ct);
        string Who(Guid id) => id == callerId ? "Bạn" : names.GetValueOrDefault(id) ?? "Nhân viên được đổi ca";
        await ScheduleGuard.EnsureAllowedAsync(assignments,
        [
            new ScheduleChange(swap.ColleagueId, Who(swap.ColleagueId), [mine], theirs == null ? [] : [theirs.Id]),
            new ScheduleChange(swap.RequesterId, Who(swap.RequesterId), theirs == null ? [] : [theirs], [mine.Id])
        ], ct);
    }
}

/// <summary>A staff member offers one of their shifts to a colleague of the same lot.</summary>
/// <param name="StaffUserId">The caller.</param>
/// <param name="AssignmentId">The caller's shift.</param>
/// <param name="ColleagueId">The colleague.</param>
/// <param name="ColleagueAssignmentId">The colleague's shift taken in return; null to just hand over.</param>
/// <param name="Message">Message.</param>
public sealed record CreateSwapCommand(Guid StaffUserId, Guid AssignmentId, Guid ColleagueId, Guid? ColleagueAssignmentId, string? Message) : IRequest<SwapDto>;

/// <summary>Validates <see cref="CreateSwapCommand"/>.</summary>
public sealed class CreateSwapValidator : AbstractValidator<CreateSwapCommand>
{
    /// <summary>Initializes the rules.</summary>
    public CreateSwapValidator()
    {
        RuleFor(x => x.ColleagueId).NotEmpty();
        RuleFor(x => x.Message).MaximumLength(ShiftSwapRequest.TextMaxLength);
    }
}

/// <summary>Handles <see cref="CreateSwapCommand"/>.</summary>
/// <param name="assignments">Shifts.</param>
/// <param name="requests">Requests.</param>
/// <param name="lots">Parking service (the colleague must be on duty at the lot).</param>
/// <param name="directory">Names.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class CreateSwapHandler(
    IShiftAssignmentRepository assignments,
    IStaffRequestRepository requests,
    IParkingLotGateway lots,
    IStaffDirectory directory,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IRequestHandler<CreateSwapCommand, SwapDto>
{
    /// <summary>
    /// Checks both shifts, the colleague and the working-time rules for both people, then stores the request for the colleague to answer.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The request.</returns>
    /// <exception cref="BusinessRuleException">Not a valid swap, a shift is already in another swap, or the swap leaves someone under 12 hours of rest or over 48 hours a week.</exception>
    public async Task<SwapDto> Handle(CreateSwapCommand request, CancellationToken cancellationToken)
    {
        var mine = await RequestSupport.OwnShiftAsync(assignments, request.AssignmentId, request.StaffUserId, cancellationToken);
        var colleagueLot = (await lots.GetActiveByStaffIdAsync(request.ColleagueId, cancellationToken))?.ParkingLotId;
        var theirs = request.ColleagueAssignmentId is { } id ? await assignments.GetByIdAsync(id, cancellationToken) : null;
        if (colleagueLot != mine.ParkingLotId || (request.ColleagueAssignmentId != null && theirs == null))
        {
            throw new BusinessRuleException(PayrollMessages.SwapInvalid, PayrollMessages.SwapInvalidCode);
        }

        if (await requests.AssignmentInOpenSwapAsync(mine.Id, cancellationToken) ||
            (theirs != null && await requests.AssignmentInOpenSwapAsync(theirs.Id, cancellationToken)))
        {
            throw new BusinessRuleException(PayrollMessages.SwapBusy, PayrollMessages.SwapBusyCode);
        }

        ShiftSwapRequest swap;
        try
        {
            swap = ShiftSwapRequest.Create(mine, request.ColleagueId, theirs, request.Message, time.GetUtcNow());
        }
        catch (ArgumentException)
        {
            // Same person, another lot's or someone else's shift, or a shift that has started
            throw new BusinessRuleException(PayrollMessages.SwapInvalid, PayrollMessages.SwapInvalidCode);
        }

        await SwapViews.EnsureWorkingTimeAsync(assignments, directory, swap, mine, theirs, request.StaffUserId, cancellationToken);
        requests.Add(swap);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await SwapViews.MapAsync([swap], assignments, directory, cancellationToken))[0];
    }
}

/// <summary>A staff member answers, withdraws, or lists their swaps.</summary>
/// <param name="StaffUserId">The caller.</param>
/// <param name="RequestId">The swap.</param>
/// <param name="Action">Accept, Decline or Cancel.</param>
public sealed record RespondSwapCommand(Guid StaffUserId, Guid RequestId, SwapResponse Action) : IRequest<SwapDto>;

/// <summary>A staff member's move on a swap.</summary>
public enum SwapResponse
{
    /// <summary>The colleague accepts.</summary>
    Accept = 0,

    /// <summary>The colleague declines.</summary>
    Decline = 1,

    /// <summary>The requester withdraws.</summary>
    Cancel = 2
}

/// <summary>Handles <see cref="RespondSwapCommand"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="assignments">Shifts.</param>
/// <param name="directory">Names.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class RespondSwapHandler(
    IStaffRequestRepository requests,
    IShiftAssignmentRepository assignments,
    IStaffDirectory directory,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IRequestHandler<RespondSwapCommand, SwapDto>
{
    /// <summary>
    /// Only the colleague answers and only the requester withdraws. Accepting re-checks the working-time rules for both people.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The swap.</returns>
    /// <exception cref="NotFoundException">The caller has no part in the swap.</exception>
    /// <exception cref="BusinessRuleException">Accepting would leave someone under 12 hours of rest or over 48 hours a week.</exception>
    public async Task<SwapDto> Handle(RespondSwapCommand request, CancellationToken cancellationToken)
    {
        var swap = await requests.GetSwapAsync(request.RequestId, cancellationToken);
        var party = request.Action == SwapResponse.Cancel ? swap?.RequesterId : swap?.ColleagueId;
        if (swap == null || party != request.StaffUserId)
        {
            throw new NotFoundException(PayrollMessages.SwapNotFoundCode, "requestId", PayrollMessages.SwapNotFound);
        }

        if (request.Action == SwapResponse.Accept && swap.Status == RequestStatus.Pending &&
            await assignments.GetByIdAsync(swap.RequesterAssignmentId, cancellationToken) is { } mine)
        {
            var theirs = swap.ColleagueAssignmentId is { } id ? await assignments.GetByIdAsync(id, cancellationToken) : null;
            await SwapViews.EnsureWorkingTimeAsync(assignments, directory, swap, mine, theirs, request.StaffUserId, cancellationToken);
        }

        var now = time.GetUtcNow();
        RequestSupport.Decide(() =>
        {
            if (request.Action == SwapResponse.Cancel)
            {
                swap.Cancel(now);
            }
            else
            {
                swap.Answer(request.Action == SwapResponse.Accept, now);
            }
        });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await SwapViews.MapAsync([swap], assignments, directory, cancellationToken))[0];
    }
}

/// <summary>Lists the swaps the caller sent or received.</summary>
/// <param name="StaffUserId">The caller.</param>
public sealed record GetMySwapsQuery(Guid StaffUserId) : IRequest<IReadOnlyList<SwapDto>>;

/// <summary>Handles <see cref="GetMySwapsQuery"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="assignments">Shifts.</param>
/// <param name="directory">Names.</param>
public sealed class GetMySwapsHandler(IStaffRequestRepository requests, IShiftAssignmentRepository assignments, IStaffDirectory directory)
    : IRequestHandler<GetMySwapsQuery, IReadOnlyList<SwapDto>>
{
    /// <summary>
    /// Lists the swaps, newest first.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The swaps.</returns>
    public async Task<IReadOnlyList<SwapDto>> Handle(GetMySwapsQuery request, CancellationToken cancellationToken) =>
        await SwapViews.MapAsync(await requests.GetSwapsOfStaffAsync(request.StaffUserId, cancellationToken), assignments, directory, cancellationToken);
}

/// <summary>Lists a lot's swaps.</summary>
/// <param name="LotId">The lot.</param>
/// <param name="Status">Only this state.</param>
public sealed record GetLotSwapsQuery(Guid LotId, RequestStatus? Status) : IRequest<IReadOnlyList<SwapDto>>;

/// <summary>Handles <see cref="GetLotSwapsQuery"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="assignments">Shifts.</param>
/// <param name="directory">Names.</param>
public sealed class GetLotSwapsHandler(IStaffRequestRepository requests, IShiftAssignmentRepository assignments, IStaffDirectory directory)
    : IRequestHandler<GetLotSwapsQuery, IReadOnlyList<SwapDto>>
{
    /// <summary>
    /// Lists the lot's swaps, newest first.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The swaps.</returns>
    public async Task<IReadOnlyList<SwapDto>> Handle(GetLotSwapsQuery request, CancellationToken cancellationToken) =>
        await SwapViews.MapAsync(await requests.GetSwapsByLotAsync(request.LotId, request.Status, cancellationToken), assignments, directory, cancellationToken);
}

/// <summary>The lot manager approves (the shifts change hands) or rejects an accepted swap.</summary>
/// <param name="LotId">The lot.</param>
/// <param name="RequestId">The swap.</param>
/// <param name="Approve">True to approve.</param>
/// <param name="ManagerId">The manager.</param>
/// <param name="Note">Note (required to reject).</param>
public sealed record ReviewSwapCommand(Guid LotId, Guid RequestId, bool Approve, Guid ManagerId, string? Note) : IRequest<SwapDto>;

/// <summary>Validates <see cref="ReviewSwapCommand"/>.</summary>
public sealed class ReviewSwapValidator : ReviewValidator<ReviewSwapCommand>
{
    /// <summary>Initializes the rules.</summary>
    public ReviewSwapValidator()
    {
        NoteRules(x => x.Approve, x => x.Note);
    }
}

/// <summary>Handles <see cref="ReviewSwapCommand"/>.</summary>
/// <param name="requests">Requests.</param>
/// <param name="assignments">Shifts.</param>
/// <param name="directory">Names.</param>
/// <param name="unitOfWork">Unit of work.</param>
/// <param name="time">Server clock.</param>
public sealed class ReviewSwapHandler(
    IStaffRequestRepository requests,
    IShiftAssignmentRepository assignments,
    IStaffDirectory directory,
    IUnitOfWork unitOfWork,
    TimeProvider time) : IRequestHandler<ReviewSwapCommand, SwapDto>
{
    /// <summary>
    /// Approving re-checks both shifts have not started or changed hands and that nobody ends up with overlapping
    /// shifts, then moves them.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The swap.</returns>
    /// <exception cref="NotFoundException">No such swap at the lot.</exception>
    /// <exception cref="BusinessRuleException">The swap is no longer valid, would overlap, would break a working-time rule, or is not waiting for the manager.</exception>
    public async Task<SwapDto> Handle(ReviewSwapCommand request, CancellationToken cancellationToken)
    {
        var swap = await requests.GetSwapAsync(request.RequestId, cancellationToken);
        if (swap == null || swap.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(PayrollMessages.SwapNotFoundCode, "requestId", PayrollMessages.SwapNotFound);
        }

        var now = time.GetUtcNow();
        if (!request.Approve)
        {
            RequestSupport.Decide(() => swap.Reject(request.ManagerId, now, request.Note!));
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return (await SwapViews.MapAsync([swap], assignments, directory, cancellationToken))[0];
        }

        RequestSupport.Decide(() => swap.Approve(request.ManagerId, now, request.Note));
        var mine = await assignments.GetByIdAsync(swap.RequesterAssignmentId, cancellationToken);
        var theirs = swap.ColleagueAssignmentId is { } id ? await assignments.GetByIdAsync(id, cancellationToken) : null;
        var stillValid = mine is { } m && m.StaffUserId == swap.RequesterId && m.StartsAt > now &&
                         (swap.ColleagueAssignmentId == null || (theirs is { } t && t.StaffUserId == swap.ColleagueId && t.StartsAt > now));
        if (!stillValid)
        {
            throw new BusinessRuleException(PayrollMessages.SwapInvalid, PayrollMessages.SwapInvalidCode);
        }

        if (await OverlapsAsync(swap.ColleagueId, mine!, theirs, cancellationToken) ||
            (theirs != null && await OverlapsAsync(swap.RequesterId, theirs, mine!, cancellationToken)))
        {
            throw new BusinessRuleException(PayrollMessages.SwapBusy, PayrollMessages.SwapBusyCode);
        }

        await SwapViews.EnsureWorkingTimeAsync(assignments, directory, swap, mine!, theirs, callerId: null, cancellationToken);
        mine!.Reassign(swap.ColleagueId, request.ManagerId, now);
        theirs?.Reassign(swap.RequesterId, request.ManagerId, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (await SwapViews.MapAsync([swap], assignments, directory, cancellationToken))[0];
    }

    /// <summary>
    /// Whether a person already has a shift overlapping one they are about to take (ignoring the one they give away).
    /// </summary>
    /// <param name="staffUserId">The person.</param>
    /// <param name="taking">The shift they take.</param>
    /// <param name="givingAway">The shift they give away, if any.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>True when they would have overlapping shifts.</returns>
    private async Task<bool> OverlapsAsync(Guid staffUserId, ShiftAssignment taking, ShiftAssignment? givingAway, CancellationToken ct) =>
        (await assignments.GetByStaffAndTimeRangeAsync(staffUserId, taking.StartsAt, taking.EndsAt, ct)).Any(s => s.Id != givingAway?.Id);
}

/// <summary>A colleague of the caller's lot and their upcoming shifts (to pick one to swap with).</summary>
/// <param name="StaffUserId">The colleague.</param>
/// <param name="FullName">Their name.</param>
/// <param name="Shifts">Their shifts of the next 14 days that have not started.</param>
public sealed record SwapCandidateDto(Guid StaffUserId, string? FullName, IReadOnlyList<SwapShiftDto> Shifts);

/// <summary>Lists the caller's colleagues on duty at the same lot, with their upcoming shifts.</summary>
/// <param name="StaffUserId">The caller.</param>
public sealed record GetSwapCandidatesQuery(Guid StaffUserId) : IRequest<IReadOnlyList<SwapCandidateDto>>;

/// <summary>Handles <see cref="GetSwapCandidatesQuery"/>.</summary>
/// <param name="lots">Parking service (who is on duty).</param>
/// <param name="assignments">Shifts.</param>
/// <param name="directory">Names.</param>
/// <param name="time">Server clock.</param>
public sealed class GetSwapCandidatesHandler(IParkingLotGateway lots, IShiftAssignmentRepository assignments, IStaffDirectory directory, TimeProvider time)
    : IRequestHandler<GetSwapCandidatesQuery, IReadOnlyList<SwapCandidateDto>>
{
    private const int DaysAhead = 14;

    /// <summary>
    /// Lists the colleagues by name; nobody when the caller is not on duty anywhere.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The colleagues.</returns>
    public async Task<IReadOnlyList<SwapCandidateDto>> Handle(GetSwapCandidatesQuery request, CancellationToken cancellationToken)
    {
        var duty = await lots.GetActiveByStaffIdAsync(request.StaffUserId, cancellationToken);
        if (duty == null)
        {
            return [];
        }

        var now = time.GetUtcNow();
        var today = ShiftFormat.VietnamToday(now);
        var colleagues = (await lots.GetActiveAssignmentsByLotIdAsync(duty.ParkingLotId, cancellationToken))
            .Select(a => a.StaffUserId).Where(id => id != request.StaffUserId).Distinct().ToList();
        var shifts = (await assignments.GetByLotAndDateRangeAsync(duty.ParkingLotId, today, today.AddDays(DaysAhead), cancellationToken))
            .Where(s => s.StartsAt > now).ToList();
        var names = await RequestSupport.NamesAsync(directory, colleagues, cancellationToken);
        return colleagues
            .Select(id => new SwapCandidateDto(id, names.GetValueOrDefault(id), shifts.Where(s => s.StaffUserId == id)
                .Select(s => new SwapShiftDto(s.Id, s.Shift.Name, ShiftFormat.Date(s.WorkDate), s.StartsAt, s.EndsAt)).ToList()))
            .OrderBy(c => c.FullName == null).ThenBy(c => c.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }
}
