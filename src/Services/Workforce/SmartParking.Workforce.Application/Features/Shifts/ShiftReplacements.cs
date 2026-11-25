using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using NotFoundException = SmartParking.Workforce.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Lists active lot staff with their availability to replace the person currently assigned to a shift.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="AssignmentId">The shift assignment identifier.</param>
public sealed record GetReplacementCandidatesQuery(Guid LotId, Guid AssignmentId)
    : IRequest<IReadOnlyList<ReplacementCandidateDto>>;

/// <summary>
/// Handles <see cref="GetReplacementCandidatesQuery"/>.
/// </summary>
public sealed class GetReplacementCandidatesHandler
    : IRequestHandler<GetReplacementCandidatesQuery, IReadOnlyList<ReplacementCandidateDto>>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IParkingLotGateway _lots;
    private readonly IStaffDirectory _staffDirectory;
    private readonly IStaffRequestRepository _requests;

    /// <summary>
    /// Initializes a new instance of the <see cref="GetReplacementCandidatesHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="lots">The parking lot gateway.</param>
    /// <param name="staffDirectory">The Identity staff directory.</param>
    /// <param name="requests">The staff request repository.</param>
    public GetReplacementCandidatesHandler(
        IShiftAssignmentRepository assignments,
        IParkingLotGateway lots,
        IStaffDirectory staffDirectory,
        IStaffRequestRepository requests)
    {
        _assignments = assignments;
        _lots = lots;
        _staffDirectory = staffDirectory;
        _requests = requests;
    }

    /// <summary>
    /// Evaluates active staff at the lot for replacing the assignment, ordering available candidates first.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The replacement candidates.</returns>
    /// <exception cref="NotFoundException">The assignment does not exist in the lot.</exception>
    public async Task<IReadOnlyList<ReplacementCandidateDto>> Handle(
        GetReplacementCandidatesQuery request,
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

        return await ShiftReplacementSupport.EvaluateCandidatesAsync(
            request.LotId,
            assignment.StaffUserId,
            assignment,
            _lots,
            _staffDirectory,
            _assignments,
            _requests,
            cancellationToken);
    }
}

/// <summary>
/// Replaces the staff member assigned to an unstarted shift and records an audit log entry.
/// </summary>
/// <param name="LotId">The parking lot identifier.</param>
/// <param name="AssignmentId">The shift assignment identifier.</param>
/// <param name="StaffUserId">The incoming replacement staff user identifier.</param>
/// <param name="Reason">The replacement reason.</param>
/// <param name="ManagerId">The manager performing the replacement.</param>
public sealed record ReplaceShiftStaffCommand(
    Guid LotId,
    Guid AssignmentId,
    Guid StaffUserId,
    string Reason,
    Guid ManagerId) : IRequest<AssignmentDto>;

/// <summary>
/// Validates <see cref="ReplaceShiftStaffCommand"/>.
/// </summary>
public sealed class ReplaceShiftStaffCommandValidator : AbstractValidator<ReplaceShiftStaffCommand>
{
    /// <summary>
    /// Initializes the replacement validation rules.
    /// </summary>
    public ReplaceShiftStaffCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.AssignmentId).NotEmpty();
        RuleFor(x => x.StaffUserId).NotEmpty();
        RuleFor(x => x.ManagerId).NotEmpty();
        RuleFor(x => x.Reason)
            .NotEmpty()
            .Must(r => !string.IsNullOrWhiteSpace(r) && r.Trim().Length <= ShiftReplacementLog.ReasonMaxLength)
            .WithMessage($"Lý do đổi người phải từ 1 đến {ShiftReplacementLog.ReasonMaxLength} ký tự.");
    }
}

/// <summary>
/// Handles <see cref="ReplaceShiftStaffCommand"/>.
/// </summary>
public sealed class ReplaceShiftStaffHandler : IRequestHandler<ReplaceShiftStaffCommand, AssignmentDto>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendance;
    private readonly IShiftReplacementLogRepository _replacementLogs;
    private readonly IParkingLotGateway _lots;
    private readonly IStaffRequestRepository _requests;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _notifications;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReplaceShiftStaffHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendance">The attendance repository.</param>
    /// <param name="replacementLogs">The replacement log repository.</param>
    /// <param name="lots">The parking lot gateway.</param>
    /// <param name="requests">The staff request repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="notifications">The notification sender.</param>
    /// <param name="timeProvider">The application clock.</param>
    public ReplaceShiftStaffHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendance,
        IShiftReplacementLogRepository replacementLogs,
        IParkingLotGateway lots,
        IStaffRequestRepository requests,
        IUnitOfWork unitOfWork,
        INotificationSender notifications,
        TimeProvider timeProvider)
    {
        _assignments = assignments;
        _attendance = attendance;
        _replacementLogs = replacementLogs;
        _lots = lots;
        _requests = requests;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Validates replacement rules, reassigns the shift, saves the audit log, and notifies both staff members.
    /// </summary>
    /// <param name="request">The replacement command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated assignment DTO.</returns>
    /// <exception cref="NotFoundException">The assignment does not exist in the lot.</exception>
    /// <exception cref="BusinessRuleException">The shift started, same person was chosen, or candidate is ineligible.</exception>
    public async Task<AssignmentDto> Handle(ReplaceShiftStaffCommand request, CancellationToken cancellationToken)
    {
        var assignment = await _assignments.GetByIdAsync(request.AssignmentId, cancellationToken);
        if (assignment == null || assignment.ParkingLotId != request.LotId)
        {
            throw new NotFoundException(
                ShiftMessages.ShiftAssignmentNotFoundCode,
                "assignmentId",
                ShiftMessages.ShiftAssignmentNotFound);
        }

        var attendance = await _attendance.GetByAssignmentIdAsync(assignment.Id, cancellationToken);
        var now = _timeProvider.GetUtcNow();
        if (now >= assignment.StartsAt || attendance?.ClockInAt != null)
        {
            throw new BusinessRuleException(
                ShiftMessages.ShiftAssignmentStarted,
                ShiftMessages.ShiftAssignmentStartedCode);
        }

        if (request.StaffUserId == assignment.StaffUserId)
        {
            throw new BusinessRuleException(
                ShiftMessages.ShiftSameStaff,
                ShiftMessages.ShiftSameStaffCode);
        }

        var activeStaffIds = (await _lots.GetActiveAssignmentsByLotIdAsync(request.LotId, cancellationToken))
            .Select(x => x.StaffUserId)
            .ToHashSet();

        await ShiftReplacementSupport.EnsureCandidateEligibleAsync(
            request.StaffUserId,
            assignment,
            activeStaffIds,
            _assignments,
            _requests,
            cancellationToken);

        var oldStaffUserId = assignment.StaffUserId;
        var shiftName = assignment.Shift?.Name ?? string.Empty;
        var log = ShiftReplacementLog.Create(
            assignment.Id,
            assignment.ParkingLotId,
            oldStaffUserId,
            request.StaffUserId,
            request.Reason,
            request.ManagerId,
            now);

        assignment.Reassign(request.StaffUserId, request.ManagerId, now);
        await _replacementLogs.AddAsync(log, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var shortDate = ShiftReplacementSupport.FormatShortDate(assignment.WorkDate);
        await _notifications.SendAsync(
            new NotificationMessage(
                oldStaffUserId,
                "Shift",
                "Đổi ca làm việc",
                $"Bạn đã được đổi khỏi ca {shiftName} ngày {shortDate}",
                "/staff/shifts",
                assignment.Id.ToString(),
                $"workforce-replace-{log.Id}-old",
                SendEmail: false),
            cancellationToken);

        await ShiftReplacementSupport.NotifyAssignedReplacementAsync(
            _notifications,
            request.StaffUserId,
            assignment.Id,
            shiftName,
            assignment.WorkDate,
            assignment.StartsAt,
            assignment.EndsAt,
            $"workforce-replace-{log.Id}-new",
            cancellationToken);

        return AssignmentDto.From(assignment, shiftName, attendance, now);
    }
}
