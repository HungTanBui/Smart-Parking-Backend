using SmartParking.Shared.Contracts.Auditing;
using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using DetailedBusinessRuleException = SmartParking.Parking.Application.Common.Models.Exceptions.BusinessRuleException;

namespace SmartParking.Parking.Application.Features.Staff;

/// <summary>
/// The lot owner puts a staff member on duty at one of their lots. The caller must own the lot (checked by
/// the API). Only active Staff accounts can be assigned, and only if they are not on duty at any lot.
/// </summary>
public record AssignLotStaffCommand(
    Guid LotId,
    Guid StaffUserId,
    string? Note,
    Guid ManagerId,
    bool NotifyStaffOnly = true) : IRequest<LotStaffChangeResult>;

/// <summary>
/// The member as the staff page shows it, plus the lot name / code for the real-time notice to the staff member.
/// </summary>
public sealed record LotStaffChangeResult(LotStaffMemberDto Member, Guid LotId, string LotName, string LotCode);

public class AssignLotStaffCommandValidator : AbstractValidator<AssignLotStaffCommand>
{
    public AssignLotStaffCommandValidator()
    {
        RuleFor(x => x.StaffUserId).NotEmpty().WithMessage(ManagerStaffMessages.StaffRequired);
        RuleFor(x => x.Note).MaximumLength(500).WithMessage(ManagerStaffMessages.NoteTooLong);
    }
}

public class AssignLotStaffHandler : IRequestHandler<AssignLotStaffCommand, LotStaffChangeResult>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IStaffDirectory _directory;
    private readonly IStaffAssignmentWriter _writer;
    private readonly IParkingLotRepository _lots;
    private readonly ILotStatusChangedNotifier? _notifier;

    public AssignLotStaffHandler(
        IStaffDirectory directory,
        IStaffAssignmentWriter writer,
        IParkingLotRepository lots,
        ILotStatusChangedNotifier? notifier = null,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _directory = directory;
        _writer = writer;
        _lots = lots;
        _notifier = notifier;
    }

    /// <summary>
    /// Checks the account with Identity (422 when it is not an active Staff, 503 when Identity is down), then
    /// saves the assignment unless the person is already on duty somewhere (409).
    /// </summary>
    public async Task<LotStaffChangeResult> Handle(AssignLotStaffCommand request, CancellationToken cancellationToken)
    {
        var person = await LotStaffEligibility.EnsureAssignableAsync(_directory, request.StaffUserId, cancellationToken);

        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note;
        var assignment = StaffAssignment.Create(request.StaffUserId, request.LotId, request.ManagerId, note);
        if (!await _writer.TryAddIfStaffUnassignedAsync(assignment, cancellationToken))
        {
            throw new ConflictException(ManagerStaffMessages.AlreadyAssigned, ErrorCodes.CODE_STAFF_ALREADY_ASSIGNED);
        }

        // shortcut: the writer commits in its own transaction, so the audit row follows it (best-effort); move into the writer if assignments must never go unaudited.
        if (_auditTrail != null)
            await _auditTrail.WriteNowAsync(new AuditEntry(AuditModules.Parking, AuditActions.StaffAssign, "StaffAssignment", assignment.Id.ToString())
            {
                LotId = request.LotId,
                After = new { staffUserId = request.StaffUserId }
            }, cancellationToken);
        var lot = await _lots.GetByIdAsync(request.LotId, cancellationToken);
        var lotName = lot?.Name ?? string.Empty;
        var lotCode = lot?.Code ?? string.Empty;
        var member = new LotStaffMemberDto(
            person.UserId, person.FullName, person.PhoneNumber, person.IsActive, assignment.AssignedFrom.UtcDateTime, assignment.Note);

        if (_notifier != null && request.NotifyStaffOnly)
        {
            await _notifier.NotifyStaffAssignmentChangedAsync(
                new StaffAssignmentChangedNotice(
                    member.StaffUserId,
                    request.LotId,
                    lotName,
                    lotCode,
                    member.Note,
                    DateTimeOffset.UtcNow),
                broadcastToAll: false,
                cancellationToken);
        }

        return new LotStaffChangeResult(member, request.LotId, lotName, lotCode);
    }
}

/// <summary>Who may be put on duty at a lot; shared by the lot owner's route and the older /staff-assignments route.</summary>
public static class LotStaffEligibility
{
    /// <summary>
    /// Returns the person when Identity knows them as an active Staff account; otherwise 400 STAFF_NOT_ELIGIBLE
    /// (500 when Identity cannot be reached).
    /// </summary>
    /// <param name="directory">Identity lookup.</param>
    /// <param name="staffUserId">The person to assign.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The staff member's profile.</returns>
    public static async Task<StaffBasicInfo> EnsureAssignableAsync(IStaffDirectory directory, Guid staffUserId, CancellationToken cancellationToken)
    {
        var person = await directory.FindAsync(staffUserId, cancellationToken);
        if (person == null || !person.IsActive || !string.Equals(person.Role, "Staff", StringComparison.OrdinalIgnoreCase))
        {
            throw new DetailedBusinessRuleException(ManagerStaffMessages.NotEligibleCode, "staffUserId", ManagerStaffMessages.NotEligible);
        }

        return person;
    }
}
