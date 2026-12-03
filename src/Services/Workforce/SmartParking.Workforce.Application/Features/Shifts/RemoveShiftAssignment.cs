using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Removes an unstarted shift assignment from a parking lot schedule, optionally keeping an open vacancy.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="AssignmentId">The shift-assignment identifier.</param>
/// <param name="KeepVacancy">When true, records an open shift vacancy so a replacement can be assigned later.</param>
/// <param name="ManagerId">The manager performing the removal.</param>
public sealed record RemoveShiftAssignmentCommand(
    Guid LotId,
    Guid AssignmentId,
    bool KeepVacancy = false,
    Guid? ManagerId = null) : IRequest;

/// <summary>
/// Handles removal of unstarted shift assignments.
/// </summary>
public sealed class RemoveShiftAssignmentHandler : IRequestHandler<RemoveShiftAssignmentCommand>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendance;
    private readonly IShiftVacancyRepository _vacancies;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly IAttendanceCorrectionRepository? _corrections;

    /// <summary>
    /// Initializes a new instance of the <see cref="RemoveShiftAssignmentHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift-assignment repository.</param>
    /// <param name="attendance">The attendance repository.</param>
    /// <param name="vacancies">The shift-vacancy repository.</param>
    /// <param name="unitOfWork">The parking unit of work.</param>
    /// <param name="timeProvider">The application clock.</param>
    /// <param name="corrections">Optional attendance correction repository.</param>
    public RemoveShiftAssignmentHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendance,
        IShiftVacancyRepository vacancies,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        IAttendanceCorrectionRepository? corrections = null)
    {
        _assignments = assignments;
        _attendance = attendance;
        _vacancies = vacancies;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _corrections = corrections;
    }

    /// <summary>
    /// Removes the lot-scoped assignment unless its attendance has a clock-in timestamp or an attendance correction exists.
    /// </summary>
    /// <param name="request">The removal command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the removal operation.</returns>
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

        if (_corrections != null && await _corrections.ExistsForAssignmentAsync(request.AssignmentId, cancellationToken))
        {
            throw new BusinessRuleException(
                ShiftMessages.ShiftAssignmentHasCorrection,
                ShiftMessages.ShiftAssignmentHasCorrectionCode);
        }

        if (request.KeepVacancy)
        {
            var actorId = request.ManagerId is { } managerId && managerId != Guid.Empty
                ? managerId
                : assignment.AssignedBy;
            var vacancy = ShiftVacancy.FromAssignment(
                assignment,
                assignment.Shift?.Name ?? string.Empty,
                VacancyReason.Removed,
                leaveRequestId: null,
                actorId,
                _timeProvider.GetUtcNow());
            await _vacancies.AddAsync(vacancy, cancellationToken);
        }

        _assignments.Remove(assignment);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
