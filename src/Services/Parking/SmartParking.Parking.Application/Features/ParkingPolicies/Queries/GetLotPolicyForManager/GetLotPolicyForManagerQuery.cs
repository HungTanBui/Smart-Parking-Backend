using MediatR;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Queries.GetLotPolicyForManager;

/// <summary>The lot's own published version, its draft and the SPACEIN default (lot manager or admin).</summary>
/// <param name="Caller">The signed-in caller.</param>
/// <param name="LotId">Lot id.</param>
public record GetLotPolicyForManagerQuery(LotCaller Caller, Guid LotId) : IRequest<ManagerLotPolicyDto>;

/// <summary>Handles <see cref="GetLotPolicyForManagerQuery"/>.</summary>
public class GetLotPolicyForManagerHandler : IRequestHandler<GetLotPolicyForManagerQuery, ManagerLotPolicyDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingPolicyRepository _policies;
    private readonly LotAccess _lotAccess;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="lots">Lot repository.</param>
    /// <param name="policies">Policy repository.</param>
    /// <param name="lotAccess">Per-lot access rules.</param>
    public GetLotPolicyForManagerHandler(IParkingLotRepository lots, IParkingPolicyRepository policies, LotAccess lotAccess)
    {
        _lots = lots;
        _policies = policies;
        _lotAccess = lotAccess;
    }

    /// <summary>
    /// Checks access and reads the manager view.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Published version, draft and default policy.</returns>
    public async Task<ManagerLotPolicyDto> Handle(GetLotPolicyForManagerQuery request, CancellationToken cancellationToken)
    {
        await ParkingPolicyRules.EnsureCanManageAsync(_lots, _lotAccess, request.Caller, request.LotId, cancellationToken);
        return await ParkingPolicyRules.BuildManagerViewAsync(_policies, request.LotId, cancellationToken);
    }
}
