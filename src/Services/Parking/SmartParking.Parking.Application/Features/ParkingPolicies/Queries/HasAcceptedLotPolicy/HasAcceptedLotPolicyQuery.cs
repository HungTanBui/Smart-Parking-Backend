using MediatR;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Queries.HasAcceptedLotPolicy;

/// <summary>Whether a customer accepted the policy version in force at a lot.</summary>
/// <param name="Accepted">The customer accepted this exact version.</param>
/// <param name="PolicyVersionId">The version in force (the lot's own, otherwise the SPACEIN default).</param>
public sealed record LotPolicyAcceptanceResult(bool Accepted, Guid PolicyVersionId);

/// <summary>
/// Internal check for other services (gRPC HasAcceptedLotPolicy): did the user accept the policy in force at the lot?
/// </summary>
/// <param name="UserId">Customer.</param>
/// <param name="LotId">Lot id.</param>
public sealed record HasAcceptedLotPolicyQuery(Guid UserId, Guid LotId) : IRequest<LotPolicyAcceptanceResult?>;

/// <summary>Handles <see cref="HasAcceptedLotPolicyQuery"/>.</summary>
public sealed class HasAcceptedLotPolicyHandler : IRequestHandler<HasAcceptedLotPolicyQuery, LotPolicyAcceptanceResult?>
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingPolicyRepository _policies;

    /// <summary>
    /// Creates the handler.
    /// </summary>
    /// <param name="lots">Lot repository.</param>
    /// <param name="policies">Policy repository.</param>
    public HasAcceptedLotPolicyHandler(IParkingLotRepository lots, IParkingPolicyRepository policies)
    {
        _lots = lots;
        _policies = policies;
    }

    /// <summary>
    /// Finds the version in force and the user's acceptance of that exact version.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The acceptance state, or null when the lot does not exist or is deactivated.</returns>
    public async Task<LotPolicyAcceptanceResult?> Handle(HasAcceptedLotPolicyQuery request, CancellationToken cancellationToken)
    {
        // A deactivated lot is reported like a missing one (customers cannot read or accept its policy),
        // so Booking falls back to the errors it reported before the policy check existed.
        var lot = await _lots.GetSummaryAsync(request.LotId, cancellationToken);
        if (lot == null || !lot.IsActive)
        {
            return null;
        }

        var effective = await ParkingPolicyRules.GetEffectiveAsync(_policies, request.LotId, cancellationToken);
        var acceptance = await _policies.GetAcceptanceAsync(request.UserId, effective.Id, cancellationToken);

        return new LotPolicyAcceptanceResult(acceptance != null, effective.Id);
    }
}
