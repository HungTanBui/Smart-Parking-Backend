using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Domain.Interfaces;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Removes an unstarted shift assignment from a parking lot schedule.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="AssignmentId">The shift-assignment identifier.</param>
public sealed record RemoveShiftAssignmentCommand(Guid LotId, Guid AssignmentId) : IRequest;

/// <summary>
/// Handles removal of unstarted shift assignments.
/// </summary>
public sealed class RemoveShiftAssignmentHandler : IRequestHandler<RemoveShiftAssignmentCommand>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendance;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// Initializes a new instance of the <see cref="RemoveShiftAssignmentHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift-assignment repository.</param>
    /// <param name="attendance">The attendance repository.</param>
    /// <param name="unitOfWork">The parking unit of work.</param>
    public RemoveShiftAssignmentHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendance,
        IUnitOfWork unitOfWork)
    {
        _assignments = assignments;
        _attendance = attendance;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Removes the lot-scoped assignment unless its attendance has a clock-in timestamp.
    /// </summary>
    /// <param name="request">The removal command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task Handle(RemoveShiftAssignmentCommand request, CancellationToken cancellationToken)
    {
        var assignment = await _assignments.GetByIdAsync(request.AssignmentId, cancellationToken);
        if (assignment == null || assignment.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(
                ShiftMessages.ShiftAssignmentNotFoundCode,
                "assignmentId",
                ShiftMessages.ShiftAssignmentNotFound);
        }

        var attendance = await _attendance.GetByAssignmentIdAsync(request.AssignmentId, cancellationToken);
        if (attendance?.ClockInAt != null)
        {
            throw new BusinessRuleException(
                ShiftMessages.ShiftAssignmentStarted,
                ShiftMessages.ShiftAssignmentStartedCode);
        }

        _assignments.Remove(assignment);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
