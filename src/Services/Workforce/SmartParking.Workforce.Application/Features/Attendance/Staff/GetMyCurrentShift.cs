using SmartParking.Workforce.Application.Interfaces;
using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;

namespace SmartParking.Workforce.Application.Features.StaffAttendance;

/// <summary>
/// Requests the authenticated staff member's currently open or working assignment.
/// </summary>
public sealed record GetMyCurrentShiftQuery(Guid StaffUserId) : IRequest<AssignmentDto?>;

/// <summary>
/// Validates the current-shift request.
/// </summary>
public sealed class GetMyCurrentShiftQueryValidator : AbstractValidator<GetMyCurrentShiftQuery>
{
    /// <summary>
    /// Initializes the current-shift validator.
    /// </summary>
    public GetMyCurrentShiftQueryValidator()
    {
        RuleFor(x => x.StaffUserId).NotEmpty();
    }
}

/// <summary>
/// Finds an assignment whose clock-in window is open or whose attendance is still working.
/// </summary>
public sealed class GetMyCurrentShiftHandler : IRequestHandler<GetMyCurrentShiftQuery, AssignmentDto?>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IParkingLotGateway _lots;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes the current-shift handler.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="lots">The parking lot repository.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public GetMyCurrentShiftHandler(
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
    /// Returns the first open or working assignment ordered by its start time, or null when none exists.
    /// </summary>
    /// <param name="request">The current-shift request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The current assignment DTO, or null.</returns>
    public async Task<AssignmentDto?> Handle(
        GetMyCurrentShiftQuery request,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var today = ShiftFormat.VietnamToday(now);
        var assignments = await _assignments.GetByStaffAndDateRangeAsync(
            request.StaffUserId,
            today.AddDays(-1),
            today.AddDays(1),
            cancellationToken);
        var attendanceByAssignment = (await _attendances.GetByAssignmentIdsAsync(
                assignments.Select(x => x.Id).ToArray(),
                cancellationToken))
            .ToDictionary(x => x.ShiftAssignmentId);

        foreach (var assignment in assignments)
        {
            var attendance = attendanceByAssignment.GetValueOrDefault(assignment.Id);
            var state = ShiftClock.Evaluate(assignment, attendance, now);
            if (state.Phase is not (AttendancePhase.Open or AttendancePhase.Working))
            {
                continue;
            }

            var lotName = (await _lots.GetSummaryAsync(assignment.ParkingLotId, cancellationToken))?.Name;
            return AssignmentDto.From(assignment, assignment.Shift.Name, attendance, now, lotName);
        }

        return null;
    }
}
