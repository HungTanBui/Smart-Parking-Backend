using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Queries.GetLotPolicyForCustomer;

/// <summary>
/// The policy in force at a lot (its own, otherwise the SPACEIN default) and whether the customer accepted it.
/// </summary>
/// <param name="LotId">Lot id.</param>
/// <param name="UserId">Signed-in customer.</param>
/// <param name="CallerIsAdmin">Admins may also read deactivated lots.</param>
public record GetLotPolicyForCustomerQuery(Guid LotId, Guid UserId, bool CallerIsAdmin) : IRequest<CustomerLotPolicyDto>;

/// <summary>Handles <see cref="GetLotPolicyForCustomerQuery"/>.</summary>
public class GetLotPolicyForCustomerHandler : IRequestHandler<GetLotPolicyForCustomerQuery, CustomerLotPolicyDto>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingPolicyRepository _policies;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="lots">Lot repository.</param>
    /// <param name="policies">Policy repository.</param>
    public GetLotPolicyForCustomerHandler(IParkingLotRepository lots, IParkingPolicyRepository policies)
    {
        _lots = lots;
        _policies = policies;
    }

    /// <summary>
    /// Reads the policy in force and the customer's acceptance of that exact version.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The policy with the acceptance state.</returns>
    public async Task<CustomerLotPolicyDto> Handle(GetLotPolicyForCustomerQuery request, CancellationToken cancellationToken)
    {
        await ParkingPolicyRules.EnsureLotVisibleAsync(_lots, request.LotId, request.CallerIsAdmin, cancellationToken);

        var effective = await ParkingPolicyRules.GetEffectiveAsync(_policies, request.LotId, cancellationToken);
        var acceptance = await _policies.GetAcceptanceAsync(request.UserId, effective.Id, cancellationToken);
        var policy = ParkingPolicyRules.ToDto(effective);

        return new CustomerLotPolicyDto(
            policy.PolicyVersionId,
            policy.LotId,
            policy.IsDefault,
            policy.VersionNumber,
            policy.Title,
            policy.Clauses,
            policy.PublishedAt,
            acceptance != null,
            acceptance?.AcceptedAtUtc);
    }
}
