using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Domain.Interfaces;
using NotFoundException = SmartParking.Parking.Application.Common.Models.Exceptions.NotFoundException;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Queries.GetLotPolicyVersion;

/// <summary>Full content of one of the lot's published or superseded versions (lot manager or admin).</summary>
/// <param name="Caller">The signed-in caller.</param>
/// <param name="LotId">Lot id.</param>
/// <param name="PolicyVersionId">Version id.</param>
public record GetLotPolicyVersionQuery(LotCaller Caller, Guid LotId, Guid PolicyVersionId) : IRequest<PolicyVersionDetailDto>;

/// <summary>Handles <see cref="GetLotPolicyVersionQuery"/>.</summary>
public class GetLotPolicyVersionHandler : IRequestHandler<GetLotPolicyVersionQuery, PolicyVersionDetailDto>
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
    public GetLotPolicyVersionHandler(IParkingLotRepository lots, IParkingPolicyRepository policies, LotAccess lotAccess)
    {
        _lots = lots;
        _policies = policies;
        _lotAccess = lotAccess;
    }

    /// <summary>
    /// Checks access and reads the version.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The version with its clauses, status, acceptance count and content hash.</returns>
    /// <exception cref="NotFoundException">
    /// The version does not belong to the lot, is a draft or is the SPACEIN default (POLICY_VERSION_NOT_FOUND).
    /// </exception>
    public async Task<PolicyVersionDetailDto> Handle(GetLotPolicyVersionQuery request, CancellationToken cancellationToken)
    {
        await ParkingPolicyRules.EnsureCanManageAsync(_lots, _lotAccess, request.Caller, request.LotId, cancellationToken);

        var entry = await _policies.GetPublishedVersionAsync(request.LotId, request.PolicyVersionId, cancellationToken)
            ?? throw new NotFoundException(
                ParkingPolicyErrorCodes.PolicyVersionNotFound, "policyVersionId", ParkingPolicyMessages.PolicyVersionNotFound);

        var version = entry.Version;
        var content = ParkingPolicyRules.ToDto(version);
        return new PolicyVersionDetailDto(
            content.PolicyVersionId,
            content.LotId,
            content.IsDefault,
            content.VersionNumber,
            content.Title,
            content.Clauses,
            content.PublishedAt,
            version.Status.ToString(),
            ParkingPolicyRules.SupersededAtOf(version),
            entry.AcceptanceCount,
            version.ContentHash);
    }
}
