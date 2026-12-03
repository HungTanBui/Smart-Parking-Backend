using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Domain.Services;
using DetailedNotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.StaffAttendance;

/// <summary>
/// Submits a staff-requested correction for a past or current assignment.
/// </summary>
public sealed record SubmitCorrectionCommand(
    Guid StaffUserId,
    Guid AssignmentId,
    DateTimeOffset? RequestedClockIn,
    DateTimeOffset? RequestedClockOut,
    string Reason) : IRequest<CorrectionDto>;

/// <summary>
/// Validates correction request fields before business-rule checks.
/// </summary>
public sealed class SubmitCorrectionCommandValidator : AbstractValidator<SubmitCorrectionCommand>
{
    /// <summary>
    /// Initializes the correction validator.
    /// </summary>
    public SubmitCorrectionCommandValidator()
    {
        RuleFor(x => x.StaffUserId).NotEmpty();
        RuleFor(x => x.AssignmentId).NotEmpty();
        RuleFor(x => x.Reason)
            .NotEmpty()
            .MinimumLength(5)
            .MaximumLength(500)
            .WithMessage("Lý do phải có từ 5 đến 500 ký tự.");
        RuleFor(x => x)
            .Must(x => x.RequestedClockIn.HasValue || x.RequestedClockOut.HasValue)
            .WithMessage("Cần cung cấp ít nhất một thời gian cần điều chỉnh.")
            .OverridePropertyName("requestedClockIn");
    }
}

/// <summary>
/// Enforces correction ownership, lock, uniqueness, and allowed-time rules.
/// </summary>
public sealed class SubmitCorrectionHandler : IRequestHandler<SubmitCorrectionCommand, CorrectionDto>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceCorrectionRepository _corrections;
    private readonly IAttendancePeriodLockRepository _locks;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes the correction handler.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="corrections">The attendance correction repository.</param>
    /// <param name="locks">The attendance lock repository.</param>
    /// <param name="unitOfWork">The persistence unit of work.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public SubmitCorrectionHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceCorrectionRepository corrections,
        IAttendancePeriodLockRepository locks,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _assignments = assignments;
        _corrections = corrections;
        _locks = locks;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Creates a pending correction when the requested times are within the assignment's correction range.
    /// </summary>
    /// <param name="request">The correction request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created correction DTO.</returns>
    public async Task<CorrectionDto> Handle(
        SubmitCorrectionCommand request,
        CancellationToken cancellationToken)
    {
        var assignment = await GetOwnedAssignmentAsync(request, cancellationToken);
        var now = _timeProvider.GetUtcNow();
        if (now < assignment.StartsAt.AddMinutes(-ShiftClock.ClockInEarlyMinutes))
        {
            throw new BusinessRuleException(
                ShiftMessages.AttendanceOutsideWindow,
                ShiftMessages.AttendanceOutsideWindowCode);
        }

        if (await _locks.IsLockedAsync(assignment.ParkingLotId, assignment.WorkDate, cancellationToken))
        {
            throw new BusinessRuleException(
                ShiftMessages.AttendancePeriodLocked,
                ShiftMessages.AttendancePeriodLockedCode);
        }

        if (await _corrections.GetPendingByAssignmentAsync(assignment.Id, cancellationToken) != null)
        {
            throw new BusinessRuleException(
                ShiftMessages.CorrectionAlreadyPending,
                ShiftMessages.CorrectionAlreadyPendingCode);
        }

        ValidateRequestedTimes(assignment, request.RequestedClockIn, request.RequestedClockOut);
        var correction = AttendanceCorrection.Create(
            assignment.Id,
            request.StaffUserId,
            assignment.ParkingLotId,
            request.RequestedClockIn,
            request.RequestedClockOut,
            request.Reason,
            now);
        await _corrections.AddAsync(correction, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return CorrectionDto.From(correction);
    }

    /// <summary>
    /// Loads an assignment and hides assignments owned by another staff member as not found.
    /// </summary>
    /// <param name="request">The correction request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The owned assignment.</returns>
    private async Task<ShiftAssignment> GetOwnedAssignmentAsync(
        SubmitCorrectionCommand request,
        CancellationToken cancellationToken)
    {
        var assignment = await _assignments.GetByIdAsync(request.AssignmentId, cancellationToken);
        if (assignment == null || assignment.StaffUserId != request.StaffUserId)
        {
            throw new DetailedNotFoundException(
                ShiftMessages.ShiftAssignmentNotFoundCode,
                "assignmentId",
                ShiftMessages.ShiftAssignmentNotFound);
        }

        return assignment;
    }

    /// <summary>
    /// Ensures requested times are ordered and lie in the assignment's correction range.
    /// </summary>
    /// <param name="assignment">The corrected assignment.</param>
    /// <param name="requestedClockIn">The optional requested clock-in.</param>
    /// <param name="requestedClockOut">The optional requested clock-out.</param>
    private static void ValidateRequestedTimes(
        ShiftAssignment assignment,
        DateTimeOffset? requestedClockIn,
        DateTimeOffset? requestedClockOut)
    {
        var earliest = assignment.StartsAt.AddHours(-2);
        var latest = assignment.EndsAt.AddHours(4);
        var invalid = requestedClockIn is { } clockIn && (clockIn < earliest || clockIn > latest) ||
                      requestedClockOut is { } clockOut && (clockOut < earliest || clockOut > latest) ||
                      requestedClockIn.HasValue && requestedClockOut.HasValue &&
                      requestedClockIn.Value > requestedClockOut.Value;
        if (invalid)
        {
            throw new BusinessRuleException(
                ShiftMessages.AttendanceTimeInvalid,
                ShiftMessages.AttendanceTimeInvalidCode);
        }
    }
}
