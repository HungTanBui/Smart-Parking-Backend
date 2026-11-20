using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Commands.DiscardLotPolicyDraft;

/// <summary>
/// Throws away the lot's draft. A draft was never shown to customers, so no acceptance can refer to it and the row
/// is deleted. A lot without a draft is left unchanged.
/// </summary>
/// <param name="Caller">The signed-in caller.</param>
/// <param name="LotId">Lot id.</param>
public record DiscardLotPolicyDraftCommand(LotCaller Caller, Guid LotId) : IRequest<ManagerLotPolicyDto>;

/// <summary>Handles <see cref="DiscardLotPolicyDraftCommand"/>.</summary>
public class DiscardLotPolicyDraftHandler : IRequestHandler<DiscardLotPolicyDraftCommand, ManagerLotPolicyDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingPolicyRepository _policies;
    private readonly LotAccess _lotAccess;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="lots">Lot repository.</param>
    /// <param name="policies">Policy repository.</param>
    /// <param name="lotAccess">Per-lot access rules.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    public DiscardLotPolicyDraftHandler(IParkingLotRepository lots, IParkingPolicyRepository policies, LotAccess lotAccess, IUnitOfWork unitOfWork)
    {
        _lots = lots;
        _policies = policies;
        _lotAccess = lotAccess;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Deletes the draft when there is one.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The manager view after discarding.</returns>
    /// <exception cref="ConflictException">The draft was published after it was read (the published version is kept).</exception>
    public async Task<ManagerLotPolicyDto> Handle(DiscardLotPolicyDraftCommand request, CancellationToken cancellationToken)
    {
        await ParkingPolicyRules.EnsureCanManageAsync(_lots, _lotAccess, request.Caller, request.LotId, cancellationToken);

        var draft = await _policies.GetByStatusAsync(request.LotId, ParkingPolicyStatus.Draft, cancellationToken);
        if (draft != null)
        {
            _policies.RemoveDraft(draft);
            try
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrencyException)
            {
                // The DELETE is guarded by the Status concurrency token, so a just-published row is never deleted
                throw new ConflictException(ParkingPolicyMessages.ConcurrentUpdate);
            }
        }

        return await ParkingPolicyRules.BuildManagerViewAsync(_policies, request.LotId, cancellationToken);
    }
}
