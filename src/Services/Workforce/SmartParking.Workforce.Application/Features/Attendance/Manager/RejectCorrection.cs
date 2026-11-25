using FluentValidation;
using MediatR;
using SmartParking.Workforce.Application.Common.Models.Exceptions;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using BusinessRuleException = SmartParking.Workforce.Application.Common.Exceptions.BusinessRuleException;

namespace SmartParking.Workforce.Application.Features.Shifts;

/// <summary>
/// Rejects a pending attendance correction request with a required manager note.
/// </summary>
public sealed record RejectCorrectionCommand(
    Guid LotId,
    Guid CorrectionId,
    string? Note,
    Guid ManagerId) : IRequest<CorrectionDto>;

public class RejectCorrectionCommandValidator : AbstractValidator<RejectCorrectionCommand>
{
    /// <summary>
    /// Initializes validation rules for <see cref="RejectCorrectionCommand"/>.
    /// </summary>
    public RejectCorrectionCommandValidator()
    {
        RuleFor(x => x.LotId).NotEmpty();
        RuleFor(x => x.CorrectionId).NotEmpty();
        RuleFor(x => x.ManagerId).NotEmpty();

        RuleFor(x => x.Note)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(n => n!.Trim().Length is >= 1 and <= 500);
    }
}

public class RejectCorrectionHandler : IRequestHandler<RejectCorrectionCommand, CorrectionDto>
{
    private readonly IAttendanceCorrectionRepository _corrections;
    private readonly IShiftAssignmentRepository _assignments;
    private readonly IAttendancePeriodLockRepository _locks;
    private readonly IStaffDirectory _directory;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="RejectCorrectionHandler"/> class.
    /// </summary>
    /// <param name="corrections">The attendance correction repository.</param>
    /// <param name="assignments">The shift assignment repository.</param>
    /// <param name="locks">The attendance period lock repository.</param>
    /// <param name="directory">The staff directory client.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="timeProvider">The server time provider.</param>
    public RejectCorrectionHandler(
        IAttendanceCorrectionRepository corrections,
        IShiftAssignmentRepository assignments,
        IAttendancePeriodLockRepository locks,
        IStaffDirectory directory,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _corrections = corrections;
        _assignments = assignments;
        _locks = locks;
        _directory = directory;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Rejects the pending correction request and records the reviewer metadata.
    /// </summary>
    /// <param name="request">The reject correction command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The updated correction DTO.</returns>
    public async Task<CorrectionDto> Handle(RejectCorrectionCommand request, CancellationToken cancellationToken)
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
        if (assignment != null && await _locks.IsLockedAsync(request.LotId, assignment.WorkDate, cancellationToken))
        {
            throw new BusinessRuleException(
                ShiftMessages.AttendancePeriodLocked,
                ShiftMessages.AttendancePeriodLockedCode);
        }

        correction.Reject(request.ManagerId, _timeProvider.GetUtcNow(), request.Note);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var directory = await _directory.GetByIdsAsync([correction.StaffUserId], cancellationToken);
        directory.Found.TryGetValue(correction.StaffUserId, out var staffInfo);

        return CorrectionDto.From(correction, staffInfo?.FullName);
    }
}
