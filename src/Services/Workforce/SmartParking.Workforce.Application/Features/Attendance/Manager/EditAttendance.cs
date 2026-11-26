using SmartParking.Shared.Contracts.Auditing;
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
/// Manager edit of an assignment's clock-in and/or clock-out times, creating the attendance row if missing,
/// recording a change log entry, and marking the attendance as Approved.
/// </summary>
public sealed record EditAttendanceCommand(
    Guid LotId,
    Guid AssignmentId,
    DateTimeOffset? ClockInAt,
    DateTimeOffset? ClockOutAt,
    string? Reason,
    Guid ManagerId) : IRequest<AttendanceRowDto>;

public class EditAttendanceCommandValidator : AbstractValidator<EditAttendanceCommand>
{
    /// <summary>
    /// Initializes validation rules for <see cref="EditAttendanceCommand"/>.
    /// </summary>
    public EditAttendanceCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.AssignmentId).NotEmpty();
        RuleFor(x => x.ManagerId).NotEmpty();

        RuleFor(x => x.Reason)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(r => r!.Trim().Length is >= 5 and <= 500);
    }
}

public class EditAttendanceHandler : IRequestHandler<EditAttendanceCommand, AttendanceRowDto>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IAttendanceChangeLogRepository _changeLogs;
    private readonly IAttendanceCorrectionRepository _corrections;
    private readonly IAttendancePeriodLockRepository _locks;
    private readonly IStaffDirectory _directory;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="EditAttendanceHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="changeLogs">The attendance change log repository.</param>
    /// <param name="corrections">The attendance correction repository.</param>
    /// <param name="locks">The attendance period lock repository.</param>
    /// <param name="directory">The staff directory client.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public EditAttendanceHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendances,
        IAttendanceChangeLogRepository changeLogs,
        IAttendanceCorrectionRepository corrections,
        IAttendancePeriodLockRepository locks,
        IStaffDirectory directory,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _assignments = assignments;
        _attendances = attendances;
        _changeLogs = changeLogs;
        _corrections = corrections;
        _locks = locks;
        _directory = directory;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Applies the manager's attendance time edit, writes an <see cref="AttendanceChangeLog"/>, and marks the attendance Approved.
    /// </summary>
    /// <param name="request">The edit command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated attendance board row.</returns>
    public async Task<AttendanceRowDto> Handle(EditAttendanceCommand request, CancellationToken cancellationToken)
    {
        var assignment = await _assignments.GetByIdAsync(request.AssignmentId, cancellationToken);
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

        if (!request.ClockInAt.HasValue && !request.ClockOutAt.HasValue)
        {
            throw new BusinessRuleException(
                ShiftMessages.AttendanceTimeInvalid,
                ShiftMessages.AttendanceTimeInvalidCode);
        }

        var now = _timeProvider.GetUtcNow();
        var attendance = await _attendances.GetByAssignmentIdAsync(assignment.Id, cancellationToken);
        var oldClockIn = attendance?.ClockInAt;
        var oldClockOut = attendance?.ClockOutAt;

        var newClockIn = request.ClockInAt?.ToUniversalTime() ?? oldClockIn;
        var newClockOut = request.ClockOutAt?.ToUniversalTime() ?? oldClockOut;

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
        attendance.Approve(request.ManagerId, now, request.Reason);

        var changeLog = AttendanceChangeLog.Create(
            assignment.Id,
            request.ManagerId,
            now,
            oldClockIn,
            oldClockOut,
            attendance.ClockInAt,
            attendance.ClockOutAt,
            request.Reason!,
            AttendanceChangeSource.ManagerEdit);
        await _changeLogs.AddAsync(changeLog, cancellationToken);

        _auditTrail?.Record(new AuditEntry(AuditModules.Workforce, AuditActions.AttendanceEdit, "ShiftAssignment", assignment.Id.ToString())
        {
            LotId = request.LotId,
            Reason = request.Reason,
            Before = new { clockIn = oldClockIn, clockOut = oldClockOut },
            After = new { clockIn = attendance.ClockInAt, clockOut = attendance.ClockOutAt }
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var pendingCorrection = await _corrections.GetPendingByAssignmentAsync(assignment.Id, cancellationToken);
        var directory = await _directory.GetByIdsAsync([assignment.StaffUserId], cancellationToken);
        directory.Found.TryGetValue(assignment.StaffUserId, out var staffInfo);

        return AttendanceRowDto.From(
            assignment,
            assignment.Shift?.Name ?? string.Empty,
            attendance,
            staffInfo?.FullName,
            pendingCorrection != null,
            isLocked: false,
            now);
    }
}
