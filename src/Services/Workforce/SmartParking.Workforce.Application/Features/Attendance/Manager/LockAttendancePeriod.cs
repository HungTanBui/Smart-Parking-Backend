using FluentValidation;
using MediatR;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using BusinessRuleException = SmartParking.Workforce.Application.Common.Exceptions.BusinessRuleException;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Locks an inclusive attendance period (1 to 62 days) for a parking lot once all rows and corrections are reviewed.
/// </summary>
public sealed record LockAttendancePeriodCommand(
    Guid LotId,
    DateOnly? From,
    DateOnly? To,
    Guid ManagerId) : IRequest<AttendancePeriodLockDto>;

public class LockAttendancePeriodCommandValidator : AbstractValidator<LockAttendancePeriodCommand>
{
    public const int MaxDays = 62;

    /// <summary>
    /// Initializes validation rules for <see cref="LockAttendancePeriodCommand"/>.
    /// </summary>
    public LockAttendancePeriodCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.ManagerId).NotEmpty();
        RuleFor(x => x.From).NotNull();
        RuleFor(x => x.To).NotNull();

        RuleFor(x => x)
            .Must(x => !x.From.HasValue || !x.To.HasValue || x.From.Value <= x.To.Value)
            .WithMessage(ShiftMessages.AttendanceTimeInvalid)
            .OverridePropertyName("from");

        RuleFor(x => x)
            .Must(x => !x.From.HasValue || !x.To.HasValue || x.To.Value.DayNumber - x.From.Value.DayNumber + 1 <= MaxDays)
            .WithMessage(ShiftMessages.AttendanceTimeInvalid)
            .OverridePropertyName("to");
    }
}

public class LockAttendancePeriodHandler : IRequestHandler<LockAttendancePeriodCommand, AttendancePeriodLockDto>
{
    private readonly IAttendancePeriodLockRepository _locks;
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IAttendanceCorrectionRepository _corrections;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="LockAttendancePeriodHandler"/> class.
    /// </summary>
    /// <param name="locks">The attendance period lock repository.</param>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="corrections">The attendance correction repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public LockAttendancePeriodHandler(
        IAttendancePeriodLockRepository locks,
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendances,
        IAttendanceCorrectionRepository corrections,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _locks = locks;
        _assignments = assignments;
        _attendances = attendances;
        _corrections = corrections;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Verifies that no overlapping lock or pending attendance/correction exists in the period, then creates the lock.
    /// </summary>
    /// <param name="request">The lock period command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created period lock DTO.</returns>
    public async Task<AttendancePeriodLockDto> Handle(
        LockAttendancePeriodCommand request,
        CancellationToken cancellationToken)
    {
        var from = request.From!.Value;
        var to = request.To!.Value;

        var existingOverlap = await _locks.GetOverlappingAsync(request.LotId, from, to, cancellationToken);
        if (existingOverlap != null)
        {
            throw new BusinessRuleException(
                ShiftMessages.AttendancePeriodLocked,
                ShiftMessages.AttendancePeriodLockedCode);
        }

        var assignments = await _assignments.GetByLotAndDateRangeAsync(request.LotId, from, to, cancellationToken);
        if (assignments.Count > 0)
        {
            var assignmentIds = assignments.Select(a => a.Id).ToList();
            var assignmentIdSet = assignmentIds.ToHashSet();

            var attendances = await _attendances.GetByAssignmentIdsAsync(assignmentIds, cancellationToken);
            if (attendances.Any(a => a.ReviewStatus == AttendanceReviewStatus.PendingReview))
            {
                throw new BusinessRuleException(
                    ShiftMessages.AttendancePendingReview,
                    ShiftMessages.AttendancePendingReviewCode);
            }

            var pendingCorrections = await _corrections.GetByLotAndStatusAsync(
                request.LotId,
                CorrectionStatus.Pending,
                cancellationToken);
            if (pendingCorrections.Any(c => assignmentIdSet.Contains(c.ShiftAssignmentId)))
            {
                throw new BusinessRuleException(
                    ShiftMessages.AttendancePendingReview,
                    ShiftMessages.AttendancePendingReviewCode);
            }
        }

        var periodLock = AttendancePeriodLock.Create(
            request.LotId,
            from,
            to,
            request.ManagerId,
            _timeProvider.GetUtcNow());

        await _locks.AddAsync(periodLock, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return AttendancePeriodLockDto.FromEntity(periodLock);
    }
}
