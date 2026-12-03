using SmartParking.Workforce.Application.Interfaces;
using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.StaffAttendance;

/// <summary>
/// Requests ended assignments in an inclusive Vietnam work-date range for the authenticated staff member.
/// </summary>
public sealed record GetMyAttendanceQuery(Guid StaffUserId, DateOnly? From, DateOnly? To)
    : IRequest<IReadOnlyList<AssignmentDto>>;

/// <summary>
/// Validates the staff attendance-history date range.
/// </summary>
public sealed class GetMyAttendanceQueryValidator : AbstractValidator<GetMyAttendanceQuery>
{
    /// <summary>
    /// Initializes the attendance-history validator.
    /// </summary>
    public GetMyAttendanceQueryValidator()
    {
        RuleFor(x => x.StaffUserId).NotEmpty();
        StaffAttendanceSupport.AddDateRangeRules(this, x => x.From, x => x.To);
    }
}

/// <summary>
/// Loads ended assignments with worked and night-minute attendance summaries.
/// </summary>
public sealed class GetMyAttendanceHandler : IRequestHandler<GetMyAttendanceQuery, IReadOnlyList<AssignmentDto>>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IParkingLotGateway _lots;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes the attendance-history handler.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="lots">The parking lot repository.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public GetMyAttendanceHandler(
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
    /// Returns assignments whose scheduled end is not later than the server time.
    /// </summary>
    /// <param name="request">The attendance-history request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ended assignment DTOs.</returns>
    public async Task<IReadOnlyList<AssignmentDto>> Handle(
        GetMyAttendanceQuery request,
        CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var today = ShiftFormat.VietnamToday(now);
        var (from, to) = StaffAttendanceSupport.ResolveRange(
            request.From,
            request.To,
            today.AddDays(-30),
            today);
        var assignments = (await _assignments.GetByStaffAndDateRangeAsync(
                request.StaffUserId,
                from,
                to,
                cancellationToken))
            .Where(x => x.EndsAt <= now)
            .ToList();
        var attendanceByAssignment = (await _attendances.GetByAssignmentIdsAsync(
                assignments.Select(x => x.Id).ToArray(),
                cancellationToken))
            .ToDictionary(x => x.ShiftAssignmentId);
        var lotNames = await LoadLotNamesAsync(assignments, cancellationToken);

        return assignments
            .Select(x => AssignmentDto.From(
                x,
                x.Shift.Name,
                attendanceByAssignment.GetValueOrDefault(x.Id),
                now,
                lotNames.GetValueOrDefault(x.ParkingLotId)))
            .ToList();
    }

    /// <summary>
    /// Loads each distinct lot name used by a set of assignments.
    /// </summary>
    /// <param name="assignments">The assignments whose lots are needed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A lot identifier to name map.</returns>
    private async Task<IReadOnlyDictionary<Guid, string?>> LoadLotNamesAsync(
        IReadOnlyCollection<ShiftAssignment> assignments,
        CancellationToken cancellationToken)
    {
        var lotNames = new Dictionary<Guid, string?>();
        foreach (var lotId in assignments.Select(x => x.ParkingLotId).Distinct())
        {
            lotNames[lotId] = (await _lots.GetSummaryAsync(lotId, cancellationToken))?.Name;
        }

        return lotNames;
    }
}
