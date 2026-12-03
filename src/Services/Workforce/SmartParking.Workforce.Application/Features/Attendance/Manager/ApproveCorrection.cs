using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Models.Exceptions;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using BusinessRuleException = SmartParking.Workforce.Application.Common.Exceptions.BusinessRuleException;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Approves a pending attendance correction, applies its requested times to the assignment's attendance,
/// writes an <see cref="AttendanceChangeLog"/>, and marks the attendance Approved.
/// </summary>
public sealed record ApproveCorrectionCommand(
    Guid LotId,
    Guid CorrectionId,
    string? Note,
    Guid ManagerId) : IRequest<CorrectionDto>;

public class ApproveCorrectionCommandValidator : AbstractValidator<ApproveCorrectionCommand>
{
    /// <summary>
    /// Initializes validation rules for <see cref="ApproveCorrectionCommand"/>.
    /// </summary>
    public ApproveCorrectionCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.CorrectionId).NotEmpty();
        RuleFor(x => x.ManagerId).NotEmpty();
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class ApproveCorrectionHandler : IRequestHandler<ApproveCorrectionCommand, CorrectionDto>
{
    private readonly IAttendanceCorrectionRepository _corrections;
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IAttendanceChangeLogRepository _changeLogs;
    private readonly IAttendancePeriodLockRepository _locks;
    private readonly IStaffDirectory _directory;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApproveCorrectionHandler"/> class.
    /// </summary>
    /// <param name="corrections">The attendance correction repository.</param>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="changeLogs">The attendance change log repository.</param>
    /// <param name="locks">The attendance period lock repository.</param>
    /// <param name="directory">The staff directory client.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public ApproveCorrectionHandler(
        IAttendanceCorrectionRepository corrections,
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendances,
        IAttendanceChangeLogRepository changeLogs,
        IAttendancePeriodLockRepository locks,
        IStaffDirectory directory,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _corrections = corrections;
        _assignments = assignments;
        _attendances = attendances;
        _changeLogs = changeLogs;
        _locks = locks;
        _directory = directory;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Approves the correction, updates or creates the attendance record, logs the time change, and saves in one unit of work.
    /// </summary>
    /// <param name="request">The approve correction command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated correction DTO.</returns>
    public async Task<CorrectionDto> Handle(ApproveCorrectionCommand request, CancellationToken cancellationToken)
    {
        var correction = await _corrections.GetByIdAsync(request.CorrectionId, cancellationToken);
        if (correction == null || correction.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(
                ShiftMessages.CorrectionNotFoundCode,
                "correctionId",
                ShiftMessages.CorrectionNotFound);
        }

        if (correction.Status != CorrectionStatus.Pending)
        {
            throw new BusinessRuleException(
                ShiftMessages.CorrectionAlreadyReviewed,
                ShiftMessages.CorrectionAlreadyReviewedCode);
        }

        var assignment = await _assignments.GetByIdAsync(correction.ShiftAssignmentId, cancellationToken);
        if (assignment == null || assignment.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(
                ShiftMessages.ShiftAssignmentNotFoundCode,
                "assignmentId",
                ShiftMessages.ShiftAssignmentNotFound);
        }

        if (await _locks.IsLockedAsync(request.LotId, assignment.WorkDate, cancellationToken))
        {
            throw new BusinessRuleException(
                ShiftMessages.AttendancePeriodLocked,
                ShiftMessages.AttendancePeriodLockedCode);
        }

        var now = _timeProvider.GetUtcNow();
        var attendance = await _attendances.GetByAssignmentIdAsync(assignment.Id, cancellationToken);
        var oldClockIn = attendance?.ClockInAt;
        var oldClockOut = attendance?.ClockOutAt;

        var newClockIn = correction.RequestedClockIn ?? oldClockIn;
        var newClockOut = correction.RequestedClockOut ?? oldClockOut;

        ManagerAttendanceRules.ValidateEditableTimes(assignment, newClockIn, newClockOut);

        if (attendance == null)
        {
            attendance = Attendance.Create(
                assignment.Id,
                assignment.ParkingLotId,
                assignment.StaffUserId,
                now);
            await _attendances.AddAsync(attendance, cancellationToken);
        }

        attendance.SetTimes(newClockIn, newClockOut, now);
        attendance.Approve(request.ManagerId, now, request.Note ?? correction.Reason);

        correction.Approve(request.ManagerId, now, request.Note);

        var changeLog = AttendanceChangeLog.Create(
            assignment.Id,
            request.ManagerId,
            now,
            oldClockIn,
            oldClockOut,
            attendance.ClockInAt,
            attendance.ClockOutAt,
            correction.Reason,
            AttendanceChangeSource.CorrectionApproved);
        await _changeLogs.AddAsync(changeLog, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var directory = await _directory.GetByIdsAsync([correction.StaffUserId], cancellationToken);
        directory.Found.TryGetValue(correction.StaffUserId, out var staffInfo);

        return CorrectionDto.From(correction, staffInfo?.FullName);
    }
}
