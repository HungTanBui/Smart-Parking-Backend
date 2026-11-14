using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Models.Exceptions;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Retrieves the time change history for a shift assignment at a parking lot.
/// </summary>
public sealed record GetAttendanceHistoryQuery(
    Guid LotId,
    Guid AssignmentId) : IRequest<IReadOnlyList<AttendanceChangeLogDto>>;

public class GetAttendanceHistoryQueryValidator : AbstractValidator<GetAttendanceHistoryQuery>
{
    /// <summary>
    /// Initializes validation rules for <see cref="GetAttendanceHistoryQuery"/>.
    /// </summary>
    public GetAttendanceHistoryQueryValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.AssignmentId).NotEmpty();
    }
}

public class GetAttendanceHistoryHandler : IRequestHandler<GetAttendanceHistoryQuery, IReadOnlyList<AttendanceChangeLogDto>>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceChangeLogRepository _changeLogs;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetAttendanceHistoryHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="changeLogs">The attendance change log repository.</param>
    public GetAttendanceHistoryHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceChangeLogRepository changeLogs)
    {
        _assignments = assignments;
        _changeLogs = changeLogs;
    }

    /// <summary>
    /// Loads the change log entries for the specified assignment in reverse chronological order.
    /// </summary>
    /// <param name="request">The history query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The list of change log entries.</returns>
    public async Task<IReadOnlyList<AttendanceChangeLogDto>> Handle(
        GetAttendanceHistoryQuery request,
        CancellationToken cancellationToken)
    {
        var assignment = await _assignments.GetByIdAsync(request.AssignmentId, cancellationToken);
        if (assignment == null || assignment.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(
                ShiftMessages.ShiftAssignmentNotFoundCode,
                "assignmentId",
                ShiftMessages.ShiftAssignmentNotFound);
        }

        var logs = await _changeLogs.GetByAssignmentAsync(request.AssignmentId, cancellationToken);
        return logs.Select(AttendanceChangeLogDto.From).ToList();
    }
}
