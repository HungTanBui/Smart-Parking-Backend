using SmartParking.Shared.Contracts.Auditing;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Commands.PublishLotPolicy;

/// <summary>
/// Puts the lot's draft in force. The previous published version of the lot is superseded, so customers who
/// accepted it must accept the new version before their next booking.
/// </summary>
/// <param name="Caller">The signed-in caller.</param>
/// <param name="LotId">Lot id.</param>
public record PublishLotPolicyCommand(LotCaller Caller, Guid LotId) : IRequest<ManagerLotPolicyDto>;

/// <summary>Handles <see cref="PublishLotPolicyCommand"/>.</summary>
public class PublishLotPolicyHandler : IRequestHandler<PublishLotPolicyCommand, ManagerLotPolicyDto>
{
    private readonly IAuditTrail? _auditTrail;
    private readonly IParkingLotRepository _lots;
    private readonly IParkingPolicyRepository _policies;
    private readonly LotAccess _lotAccess;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="lots">Lot repository.</param>
    /// <param name="policies">Policy repository.</param>
    /// <param name="lotAccess">Per-lot access rules.</param>
    /// <param name="clock">Clock.</param>
    public PublishLotPolicyHandler(
        IParkingLotRepository lots, IParkingPolicyRepository policies, LotAccess lotAccess, TimeProvider clock,
        IAuditTrail? auditTrail = null)
    {
        _auditTrail = auditTrail;
        _lots = lots;
        _policies = policies;
        _lotAccess = lotAccess;
        _clock = clock;
    }

    /// <summary>
    /// Supersedes the current version and publishes the draft (one transaction, see
    /// <see cref="IParkingPolicyRepository.PublishDraftAsync"/>).
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The manager view after publishing.</returns>
    /// <exception cref="BusinessRuleException">The lot has no draft (POLICY_DRAFT_NOT_FOUND).</exception>
    /// <exception cref="ConflictException">Another publish, save or discard of the same lot ran at the same moment.</exception>
    public async Task<ManagerLotPolicyDto> Handle(PublishLotPolicyCommand request, CancellationToken cancellationToken)
    {
        await ParkingPolicyRules.EnsureCanManageAsync(_lots, _lotAccess, request.Caller, request.LotId, cancellationToken);

        bool published;
        try
        {
            published = await _policies.PublishDraftAsync(
                request.LotId, request.Caller.UserId, _clock.GetUtcNow().UtcDateTime, cancellationToken);
        }
        catch (Exception ex) when (ex is UniqueConstraintViolationException or ConcurrencyException)
        {
            throw new ConflictException(ParkingPolicyMessages.ConcurrentUpdate);
        }

        if (!published)
        {
            throw new BusinessRuleException(ParkingPolicyMessages.DraftNotFound, ParkingPolicyErrorCodes.PolicyDraftNotFound);
        }

        // shortcut: PublishDraftAsync commits inside its own retrying transaction, so the row is written right after it (best-effort, not atomic); move into the repository transaction if publishes must never go unaudited.
        if (_auditTrail != null)
            await _auditTrail.WriteNowAsync(new AuditEntry(AuditModules.Parking, AuditActions.PolicyPublish, "ParkingPolicy", request.LotId.ToString())
            {
                LotId = request.LotId
            }, cancellationToken);
        return await ParkingPolicyRules.BuildManagerViewAsync(_policies, request.LotId, cancellationToken);
    }
}
