using FluentValidation;
using MediatR;
using SmartParking.Workforce.Domain.Interfaces;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Batch-approves attendance records for the supplied assignment IDs, skipping locked or missing-attendance rows.
/// </summary>
public sealed record ApproveAttendancesCommand(
    Guid LotId,
    IReadOnlyList<Guid> AssignmentIds,
    string? Note,
    Guid ManagerId) : IRequest<ApproveAttendancesResultDto>;

public class ApproveAttendancesCommandValidator : AbstractValidator<ApproveAttendancesCommand>
{
    public const int MaxBatchSize = 200;

    /// <summary>
    /// Initializes validation rules for <see cref="ApproveAttendancesCommand"/>.
    /// </summary>
    public ApproveAttendancesCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.ManagerId).NotEmpty();

        RuleFor(x => x.AssignmentIds)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(ids => ids.Count is >= 1 and <= MaxBatchSize);

        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class ApproveAttendancesHandler : IRequestHandler<ApproveAttendancesCommand, ApproveAttendancesResultDto>
{
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendanceRepository _attendances;
    private readonly IAttendancePeriodLockRepository _locks;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApproveAttendancesHandler"/> class.
    /// </summary>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="attendances">The attendance repository.</param>
    /// <param name="locks">The attendance period lock repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public ApproveAttendancesHandler(
        IShiftAssignmentRepository assignments,
        IAttendanceRepository attendances,
        IAttendancePeriodLockRepository locks,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _assignments = assignments;
        _attendances = attendances;
        _locks = locks;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Approves each unlocked assignment in the lot that has an attendance row and counts skipped items.
    /// </summary>
    /// <param name="request">The batch approval command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The counts of approved and skipped items.</returns>
    public async Task<ApproveAttendancesResultDto> Handle(
        ApproveAttendancesCommand request,
        CancellationToken cancellationToken)
    {
        var distinctIds = request.AssignmentIds.Distinct().ToList();
        var assignments = await _assignments.GetByIdsAsync(distinctIds, cancellationToken);
        var assignmentsById = assignments
            .Where(a => a.ParkingLotId == request.LotId)
            .ToDictionary(a => a.Id);

        var attendances = await _attendances.GetByAssignmentIdsAsync(assignmentsById.Keys.ToList(), cancellationToken);
        var attendancesByAssignmentId = attendances.ToDictionary(a => a.ShiftAssignmentId);

        var locks = await _locks.GetByLotAsync(request.LotId, cancellationToken);
        var now = _timeProvider.GetUtcNow();

        var approved = 0;
        var skipped = 0;
        var processed = new HashSet<Guid>();

        foreach (var assignmentId in request.AssignmentIds)
        {
            if (!processed.Add(assignmentId))
            {
                skipped++;
                continue;
            }

            if (!assignmentsById.TryGetValue(assignmentId, out var assignment) ||
                !attendancesByAssignmentId.TryGetValue(assignmentId, out var attendance))
            {
                skipped++;
                continue;
            }

            var isLocked = locks.Any(l => l.FromDate <= assignment.WorkDate && assignment.WorkDate <= l.ToDate);
            if (isLocked)
            {
                skipped++;
                continue;
            }

            attendance.Approve(request.ManagerId, now, request.Note);
            approved++;
        }

        if (approved > 0)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new ApproveAttendancesResultDto(approved, skipped);
    }
}
