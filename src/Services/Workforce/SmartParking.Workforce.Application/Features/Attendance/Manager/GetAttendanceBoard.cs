using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Lists attendance rows for a parking lot over an inclusive date range (at most 31 days), filtered by status.
/// </summary>
public sealed record GetAttendanceBoardQuery(
    Guid LotId,
    DateOnly? From,
    DateOnly? To,
    string? Status = "all") : IRequest<IReadOnlyList<AttendanceRowDto>>;

public class GetAttendanceBoardQueryValidator : AbstractValidator<GetAttendanceBoardQuery>
{
    public const int MaxDays = 31;
    private static readonly HashSet<string> AllowedStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "all",
        "pending",
        "late",
        "absent",
        "missing"
    };

    /// <summary>
    /// Initializes validation rules for <see cref="GetAttendanceBoardQuery"/>.
    /// </summary>
    public GetAttendanceBoardQueryValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();

        RuleFor(x => x)
            .Must(x => !x.From.HasValue || !x.To.HasValue || x.From.Value <= x.To.Value)
            .WithMessage(ShiftMessages.AttendanceTimeInvalid)
            .OverridePropertyName("from");

        RuleFor(x => x)
            .Must(x => !x.From.HasValue || !x.To.HasValue || x.To.Value.DayNumber - x.From.Value.DayNumber + 1 <= MaxDays)
            .WithMessage(ShiftMessages.AttendanceTimeInvalid)
            .OverridePropertyName("to");

        RuleFor(x => x.Status)
            .Must(s => string.IsNullOrWhiteSpace(s) || AllowedStatuses.Contains(s.Trim()))
            .WithMessage(ShiftMessages.AttendanceTimeInvalid);
    }
}

public class GetAttendanceBoardHandler : IRequestHandler<GetAttendanceBoardQuery, IReadOnlyList<AttendanceRowDto>>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IAttendanceCorrectionRepository _corrections;
    private readonly IAttendancePeriodLockRepository _locks;
    private readonly IStaffDirectory _directory;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetAttendanceBoardHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="corrections">The attendance correction repository.</param>
    /// <param name="locks">The attendance period lock repository.</param>
    /// <param name="directory">The staff directory client.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public GetAttendanceBoardHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendances,
        IAttendanceCorrectionRepository corrections,
        IAttendancePeriodLockRepository locks,
        IStaffDirectory directory,
        TimeProvider timeProvider)
    {
        _assignments = assignments;
        _attendances = attendances;
        _corrections = corrections;
        _locks = locks;
        _directory = directory;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Loads and evaluates attendance rows for the lot within the requested date range and filters by status.
    /// </summary>
    /// <param name="request">The board query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The matching attendance board rows.</returns>
    public async Task<IReadOnlyList<AttendanceRowDto>> Handle(
        GetAttendanceBoardQuery request,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var (from, to) = ManagerAttendanceRules.ResolveDateRange(request.From, request.To, now);

        var assignments = await _assignments.GetByLotAndDateRangeAsync(request.LotId, from, to, cancellationToken);
        if (assignments.Count == 0)
        {
            return [];
        }

        var assignmentIds = assignments.Select(a => a.Id).ToList();
        var attendances = await _attendances.GetByAssignmentIdsAsync(assignmentIds, cancellationToken);
        var attendanceByAssignmentId = attendances.ToDictionary(a => a.ShiftAssignmentId);

        var pendingCorrections = await _corrections.GetByLotAndStatusAsync(
            request.LotId,
            CorrectionStatus.Pending,
            cancellationToken);
        var pendingCorrectionAssignmentIds = pendingCorrections.Select(c => c.ShiftAssignmentId).ToHashSet();

        var locks = await _locks.GetByLotAsync(request.LotId, cancellationToken);
        var staffIds = assignments.Select(a => a.StaffUserId).Distinct().ToList();
        var directory = await _directory.GetByIdsAsync(staffIds, cancellationToken);

        // Started shifts first, newest on top (today's records to review land on page 1); upcoming shifts after, soonest first.
        var rows = assignments
            .OrderBy(a => a.StartsAt > now)
            .ThenBy(a => a.StartsAt > now ? a.StartsAt.Ticks : -a.StartsAt.Ticks)
            .Select(assignment =>
            {
                attendanceByAssignmentId.TryGetValue(assignment.Id, out var attendance);
                directory.Found.TryGetValue(assignment.StaffUserId, out var staffInfo);
                var isLocked = locks.Any(l => l.FromDate <= assignment.WorkDate && assignment.WorkDate <= l.ToDate);
                var hasPendingCorrection = pendingCorrectionAssignmentIds.Contains(assignment.Id);

                return AttendanceRowDto.From(
                    assignment,
                    assignment.Shift?.Name ?? string.Empty,
                    attendance,
                    staffInfo?.FullName,
                    hasPendingCorrection,
                    isLocked,
                    now);
            })
            .ToList();

        var statusFilter = string.IsNullOrWhiteSpace(request.Status) ? "all" : request.Status.Trim().ToLowerInvariant();
        return statusFilter switch
        {
            "pending" => rows.Where(r => r.ReviewStatus == nameof(AttendanceReviewStatus.PendingReview)).ToList(),
            "late" => rows.Where(r => r.IsLate).ToList(),
            "absent" => rows.Where(r => r.Phase == nameof(AttendancePhase.Absent)).ToList(),
            "missing" => rows.Where(r => r.Phase == nameof(AttendancePhase.MissingClockOut)).ToList(),
            _ => rows
        };
    }
}
