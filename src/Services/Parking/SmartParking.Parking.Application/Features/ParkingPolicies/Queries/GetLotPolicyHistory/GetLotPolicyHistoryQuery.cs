using MediatR;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.ParkingPolicies.Queries.GetLotPolicyHistory;

/// <summary>
/// The lot's own published and superseded policy versions, newest first, at most
/// <see cref="IParkingPolicyRepository.MaxHistoryEntries"/> (the newest ones; lot manager or admin).
/// </summary>
/// <param name="Caller">The signed-in caller.</param>
/// <param name="LotId">Lot id.</param>
public record GetLotPolicyHistoryQuery(LotCaller Caller, Guid LotId) : IRequest<IReadOnlyList<PolicyHistoryItemDto>>;

/// <summary>Handles <see cref="GetLotPolicyHistoryQuery"/>.</summary>
public class GetLotPolicyHistoryHandler : IRequestHandler<GetLotPolicyHistoryQuery, IReadOnlyList<PolicyHistoryItemDto>>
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
    public GetLotPolicyHistoryHandler(IParkingLotRepository lots, IParkingPolicyRepository policies, LotAccess lotAccess)
    {
        _lots = lots;
        _policies = policies;
        _lotAccess = lotAccess;
    }

    /// <summary>
    /// Checks access and lists the versions the lot has published.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The history, empty when the lot has never published a policy of its own.</returns>
    public async Task<IReadOnlyList<PolicyHistoryItemDto>> Handle(GetLotPolicyHistoryQuery request, CancellationToken cancellationToken)
    {
        await ParkingPolicyRules.EnsureCanManageAsync(_lots, _lotAccess, request.Caller, request.LotId, cancellationToken);

        var history = await _policies.GetPublishedHistoryAsync(request.LotId, cancellationToken);
        return history.Select(ToItem).ToList();
    }

    /// <summary>
    /// Maps a projected history row to its API shape.
    /// </summary>
    /// <param name="entry">Version summary with its clause and acceptance counts.</param>
    /// <returns>The history entry.</returns>
    private static PolicyHistoryItemDto ToItem(PolicyHistoryEntry entry) =>
        new(
            entry.Id,
            entry.VersionNumber,
            entry.Title,
            entry.Status.ToString(),
            entry.PublishedAtUtc,
            // Same rule as ParkingPolicyRules.SupersededAtOf: a superseded version's last update is its superseded time
            entry.Status == ParkingPolicyStatus.Superseded ? entry.UpdatedAtUtc : null,
            entry.ClauseCount,
            entry.AcceptanceCount);
}
