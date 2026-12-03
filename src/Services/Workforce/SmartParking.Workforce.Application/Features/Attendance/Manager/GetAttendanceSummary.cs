using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Computes per-staff attendance summary numbers for a parking lot over an inclusive date range.
/// </summary>
public sealed record GetAttendanceSummaryQuery(
    Guid LotId,
    DateOnly? From,
    DateOnly? To) : IRequest<IReadOnlyList<StaffAttendanceSummaryDto>>;

public class GetAttendanceSummaryQueryValidator : AbstractValidator<GetAttendanceSummaryQuery>
{
    public const int MaxDays = 62;

    /// <summary>
    /// Initializes validation rules for <see cref="GetAttendanceSummaryQuery"/>.
    /// </summary>
    public GetAttendanceSummaryQueryValidator()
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
    }
}

public class GetAttendanceSummaryHandler : IRequestHandler<GetAttendanceSummaryQuery, IReadOnlyList<StaffAttendanceSummaryDto>>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IStaffDirectory _directory;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetAttendanceSummaryHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="directory">The staff directory client.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public GetAttendanceSummaryHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendances,
        IStaffDirectory directory,
        TimeProvider timeProvider)
    {
        _assignments = assignments;
        _attendances = attendances;
        _directory = directory;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Loads assignments and attendance rows for the lot and aggregates per-staff summary metrics.
    /// </summary>
    /// <param name="request">The summary query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The per-staff attendance summary rows.</returns>
    public async Task<IReadOnlyList<StaffAttendanceSummaryDto>> Handle(
        GetAttendanceSummaryQuery request,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var (from, to) = ManagerAttendanceRules.ResolveDateRange(request.From, request.To, now);

        var assignments = await _assignments.GetByLotAndDateRangeAsync(request.LotId, from, to, cancellationToken);
        if (assignments.Count == 0)
        {
            return [];
        }

        var attendances = await _attendances.GetByAssignmentIdsAsync(
            assignments.Select(a => a.Id).ToList(),
            cancellationToken);
        var attendancesByAssignmentId = attendances.ToDictionary(a => a.ShiftAssignmentId);

        var staffIds = assignments.Select(a => a.StaffUserId).Distinct().ToList();
        var directory = await _directory.GetByIdsAsync(staffIds, cancellationToken);
        var namesByStaffId = directory.Found.ToDictionary(kvp => kvp.Key, kvp => (string?)kvp.Value.FullName);

        return Summarize(assignments, attendancesByAssignmentId, namesByStaffId, now);
    }

    /// <summary>
    /// Pure aggregation of shift assignments and attendance rows into per-staff summaries using <see cref="ShiftClock"/>.
    /// </summary>
    /// <param name="assignments">The assignments within the period.</param>
    /// <param name="attendancesByAssignmentId">Attendance rows keyed by assignment ID.</param>
    /// <param name="namesByStaffId">Staff display names keyed by staff user ID.</param>
    /// <param name="now">The current evaluation timestamp.</param>
    /// <returns>The sorted list of per-staff attendance summaries.</returns>
    public static IReadOnlyList<StaffAttendanceSummaryDto> Summarize(
        IReadOnlyCollection<ShiftAssignment> assignments,
        IReadOnlyDictionary<Guid, Attendance> attendancesByAssignmentId,
        IReadOnlyDictionary<Guid, string?> namesByStaffId,
        DateTimeOffset now)
    {
        return assignments
            .GroupBy(a => a.StaffUserId)
            .Select(group =>
            {
                var shifts = 0;
                var workedMinutes = 0;
                var nightMinutes = 0;
                var lateCount = 0;
                var earlyLeaveCount = 0;
                var absentCount = 0;
                var missingClockOutCount = 0;
                var pendingCount = 0;

                foreach (var assignment in group)
                {
                    shifts++;
                    attendancesByAssignmentId.TryGetValue(assignment.Id, out var attendance);
                    var state = ShiftClock.Evaluate(assignment, attendance, now);

                    if (attendance is { ClockInAt: { } clockIn, ClockOutAt: { } clockOut })
                    {
                        workedMinutes += ShiftClock.PaidWorkedMinutes(assignment, clockIn, clockOut);
                        nightMinutes += ShiftClock.PaidNightMinutes(assignment, clockIn, clockOut);
                    }

                    if (state.IsLate)
                    {
                        lateCount++;
                    }

                    if (state.IsEarlyLeave)
                    {
                        earlyLeaveCount++;
                    }

                    if (state.Phase == AttendancePhase.Absent)
                    {
                        absentCount++;
                    }

                    if (state.Phase == AttendancePhase.MissingClockOut)
                    {
                        missingClockOutCount++;
                    }

                    if (attendance?.ReviewStatus == AttendanceReviewStatus.PendingReview)
                    {
                        pendingCount++;
                    }
                }

                namesByStaffId.TryGetValue(group.Key, out var fullName);
                return new StaffAttendanceSummaryDto(
                    group.Key,
                    fullName,
                    shifts,
                    workedMinutes,
                    nightMinutes,
                    lateCount,
                    earlyLeaveCount,
                    absentCount,
                    missingClockOutCount,
                    pendingCount);
            })
            .OrderBy(s => s.FullName == null)
            .ThenBy(s => s.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.StaffUserId)
            .ToList();
    }
}
