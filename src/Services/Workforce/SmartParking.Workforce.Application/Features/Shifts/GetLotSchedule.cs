using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Requests a parking lot schedule for an inclusive Vietnam work-date range.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="From">The optional first work date.</param>
/// <param name="To">The optional last work date.</param>
public sealed record GetLotScheduleQuery(Guid LotId, DateOnly? From, DateOnly? To) : IRequest<ScheduleDto>;

/// <summary>
/// Validates schedule date ranges.
/// </summary>
public sealed class GetLotScheduleQueryValidator : AbstractValidator<GetLotScheduleQuery>
{
    /// <summary>
    /// Initializes the schedule-query validation rules.
    /// </summary>
    public GetLotScheduleQueryValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x).Must(x => !x.From.HasValue || !x.To.HasValue ||
                                 (x.To.Value >= x.From.Value && x.To.Value.DayNumber - x.From.Value.DayNumber < 31))
            .WithName("to")
            .WithMessage("Khoảng ngày lịch làm việc phải từ 1 đến 31 ngày.");
    }
}

/// <summary>
/// Handles manager schedule queries.
/// </summary>
public sealed class GetLotScheduleHandler : IRequestHandler<GetLotScheduleQuery, ScheduleDto>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendance;
    private readonly IParkingLotGateway _staffAssignments;
    private readonly IStaffDirectory _staffDirectory;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetLotScheduleHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift-assignment repository.</param>
    /// <param name="attendance">The attendance repository.</param>
    /// <param name="staffAssignments">The lot staff-assignment repository.</param>
    /// <param name="staffDirectory">The Identity staff directory.</param>
    /// <param name="timeProvider">The application clock.</param>
    public GetLotScheduleHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendance,
        IParkingLotGateway staffAssignments,
        IStaffDirectory staffDirectory,
        TimeProvider timeProvider)
    {
        _assignments = assignments;
        _attendance = attendance;
        _staffAssignments = staffAssignments;
        _staffDirectory = staffDirectory;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Returns active lot staff and evaluated assignments for the requested date range.
    /// </summary>
    /// <param name="request">The schedule query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lot schedule.</returns>
    public async Task<ScheduleDto> Handle(GetLotScheduleQuery request, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var (from, to) = ResolveRange(request.From, request.To, ShiftFormat.VietnamToday(now));
        var assignments = await _assignments.GetByLotAndDateRangeAsync(request.LotId, from, to, cancellationToken);
        var attendanceRows = await _attendance.GetByAssignmentIdsAsync(
            assignments.Select(x => x.Id).ToList(), cancellationToken);
        var attendanceByAssignment = attendanceRows.ToDictionary(x => x.ShiftAssignmentId);

        var activeStaff = await _staffAssignments.GetActiveAssignmentsByLotIdAsync(request.LotId, cancellationToken);
        IReadOnlyDictionary<Guid, StaffBasicInfo> people = new Dictionary<Guid, StaffBasicInfo>();
        if (activeStaff.Count > 0)
        {
            var directory = await _staffDirectory.GetByIdsAsync(
                activeStaff.Select(x => x.StaffUserId).Distinct().ToList(), cancellationToken);
            people = directory.Found;
        }

        var staff = activeStaff
            .Select(x => new ScheduleStaffDto(
                x.StaffUserId,
                people.TryGetValue(x.StaffUserId, out var person) ? person.FullName : null))
            .OrderBy(x => x.FullName == null)
            .ThenBy(x => x.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(x => x.StaffUserId)
            .ToList();

        var assignmentDtos = assignments
            .Select(x => AssignmentDto.From(
                x,
                x.Shift.Name,
                attendanceByAssignment.GetValueOrDefault(x.Id),
                now))
            .ToList();

        var warnings = SmartParking.Workforce.Domain.Services.ScheduleRules.Check(assignments, from, to).Select(ScheduleWarningDto.From).ToList();
        return new ScheduleDto(ShiftFormat.Date(from), ShiftFormat.Date(to), staff, assignmentDtos, warnings);
    }

    /// <summary>
    /// Resolves optional boundaries, defaulting an omitted range to the current Vietnam Monday through Sunday.
    /// </summary>
    /// <param name="from">The optional first date.</param>
    /// <param name="to">The optional last date.</param>
    /// <param name="today">The current Vietnam date.</param>
    /// <returns>The resolved inclusive range.</returns>
    public static (DateOnly From, DateOnly To) ResolveRange(DateOnly? from, DateOnly? to, DateOnly today)
    {
        if (from.HasValue && to.HasValue)
        {
            return (from.Value, to.Value);
        }

        if (from.HasValue)
        {
            return (from.Value, from.Value.AddDays(6));
        }

        if (to.HasValue)
        {
            return (to.Value.AddDays(-6), to.Value);
        }

        var daysSinceMonday = ((int)today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        var monday = today.AddDays(-daysSinceMonday);
        return (monday, monday.AddDays(6));
    }
}
