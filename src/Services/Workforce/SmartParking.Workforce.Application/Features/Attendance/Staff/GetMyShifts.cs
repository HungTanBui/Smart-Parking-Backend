using SmartParking.Workforce.Application.Interfaces;
using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.StaffAttendance;

/// <summary>
/// Requests the authenticated staff member's assignments in an inclusive Vietnam work-date range.
/// </summary>
public sealed record GetMyShiftsQuery(Guid StaffUserId, DateOnly? From, DateOnly? To)
    : IRequest<IReadOnlyList<AssignmentDto>>;

/// <summary>
/// Validates the staff shift-list date range.
/// </summary>
public sealed class GetMyShiftsQueryValidator : AbstractValidator<GetMyShiftsQuery>
{
    /// <summary>
    /// Initializes the shift-list validator.
    /// </summary>
    public GetMyShiftsQueryValidator()
    {
        RuleFor(x => x.StaffUserId).NotEmpty();
        StaffAttendanceSupport.AddDateRangeRules(this, x => x.From, x => x.To);
    }
}

/// <summary>
/// Loads staff assignments and their attendance state.
/// </summary>
public sealed class GetMyShiftsHandler : IRequestHandler<GetMyShiftsQuery, IReadOnlyList<AssignmentDto>>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IParkingLotGateway _lots;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes the staff shift-list handler.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="lots">The parking lot repository.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public GetMyShiftsHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendances,
        IParkingLotGateway lots,
        TimeProvider timeProvider)
    {
        _assignments = assignments;
        _attendances = attendances;
        _lots = lots;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Returns assignments ordered by start time with lot names and evaluated attendance states.
    /// </summary>
    /// <param name="request">The staff shift-list request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The matching assignment DTOs.</returns>
    public async Task<IReadOnlyList<AssignmentDto>> Handle(
        GetMyShiftsQuery request,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var today = ShiftFormat.VietnamToday(now);
        var (from, to) = StaffAttendanceSupport.ResolveRange(
            request.From,
            request.To,
            today.AddDays(-1),
            today.AddDays(7));
        var assignments = await _assignments.GetByStaffAndDateRangeAsync(
            request.StaffUserId,
            from,
            to,
            cancellationToken);
        return await MapAssignmentsAsync(assignments, now, cancellationToken);
    }

    /// <summary>
    /// Maps assignments using batched attendance and per-lot summary lookups.
    /// </summary>
    /// <param name="assignments">The assignments to map.</param>
    /// <param name="now">The evaluation timestamp.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The mapped assignment DTOs.</returns>
    private async Task<IReadOnlyList<AssignmentDto>> MapAssignmentsAsync(
        IReadOnlyList<ShiftAssignment> assignments,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var attendanceByAssignment = (await _attendances.GetByAssignmentIdsAsync(
                assignments.Select(x => x.Id).ToArray(),
                cancellationToken))
            .ToDictionary(x => x.ShiftAssignmentId);
        var lotNames = new Dictionary<Guid, string?>();
        foreach (var lotId in assignments.Select(x => x.ParkingLotId).Distinct())
        {
            lotNames[lotId] = (await _lots.GetSummaryAsync(lotId, cancellationToken))?.Name;
        }

        return assignments
            .Select(x => AssignmentDto.From(
                x,
                x.Shift.Name,
                attendanceByAssignment.GetValueOrDefault(x.Id),
                now,
                lotNames.GetValueOrDefault(x.ParkingLotId)))
            .ToList();
    }
}
