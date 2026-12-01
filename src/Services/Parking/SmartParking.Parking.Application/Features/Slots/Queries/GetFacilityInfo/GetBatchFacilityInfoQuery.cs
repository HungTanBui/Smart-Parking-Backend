using MediatR;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo;

/// <summary>
/// Query to retrieve facility overview summaries for multiple parking lots in a single batch call.
/// </summary>
/// <param name="LotIds">Requested parking lot IDs or codes (empty returns all active lots).</param>
public sealed record GetBatchFacilityInfoQuery(IReadOnlyList<string> LotIds) : IRequest<IReadOnlyList<ParkingFacilityInfoDto>>;

/// <summary>
/// Handles <see cref="GetBatchFacilityInfoQuery"/> by fetching requested active lots and per-floor slot aggregates in two database queries.
/// </summary>
public sealed class GetBatchFacilityInfoHandler : IRequestHandler<GetBatchFacilityInfoQuery, IReadOnlyList<ParkingFacilityInfoDto>>
{
    private const int MaxBatchSize = 50;
    private readonly IParkingLotRepository _lotRepository;
    private readonly IParkingSlotRepository _slotRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetBatchFacilityInfoHandler"/>.
    /// </summary>
    /// <param name="lotRepository">Parking lot repository.</param>
    /// <param name="slotRepository">Parking slot repository.</param>
    public GetBatchFacilityInfoHandler(
        IParkingLotRepository lotRepository,
        IParkingSlotRepository slotRepository)
    {
        _lotRepository = lotRepository;
        _slotRepository = slotRepository;
    }

    /// <summary>
    /// Fetches matching active parking lots and aggregates their slot and floor counts in a batch.
    /// </summary>
    /// <param name="request">Batch query containing requested lot IDs or codes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ordered list of <see cref="ParkingFacilityInfoDto"/> for found active lots.</returns>
    public async Task<IReadOnlyList<ParkingFacilityInfoDto>> Handle(
        GetBatchFacilityInfoQuery request,
        CancellationToken cancellationToken)
    {
        var normalizedInputs = NormalizeRequestedLotIds(request.LotIds);

        var lots = await _lotRepository.GetFacilitySummariesAsync(normalizedInputs, cancellationToken);
        if (lots.Count == 0)
        {
            return Array.Empty<ParkingFacilityInfoDto>();
        }

        var lotIds = lots.Select(l => l.Id).ToList();
        var floorCounts = await _slotRepository.GetStatusCountsByFloorsAsync(lotIds, cancellationToken);

        var orderedLots = OrderLotsByRequest(lots, normalizedInputs);
        return orderedLots
            .Select(lot => GetFacilityInfoHandler.BuildFacilityInfoDto(lot, floorCounts))
            .ToList();
    }

    /// <summary>
    /// Trims, resolves legacy central aliases, deduplicates, and caps requested lot identifiers.
    /// </summary>
    /// <param name="rawLotIds">Raw lot identifiers passed to the query.</param>
    /// <returns>Normalized list of distinct lot identifiers or codes.</returns>
    private static IReadOnlyList<string> NormalizeRequestedLotIds(IReadOnlyList<string>? rawLotIds)
    {
        if (rawLotIds == null || rawLotIds.Count == 0)
        {
            return Array.Empty<string>();
        }

        var result = new List<string>(Math.Min(rawLotIds.Count, MaxBatchSize));
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in rawLotIds)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;

            var trimmed = raw.Trim();
            var canonical = string.Equals(trimmed, "lot-central", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(trimmed, "central", StringComparison.OrdinalIgnoreCase)
                ? "bai-xe-nguyen-hue"
                : trimmed;

            if (seen.Add(canonical))
            {
                result.Add(canonical);
                if (result.Count >= MaxBatchSize) break;
            }
        }

        return result;
    }

    /// <summary>
    /// Orders resolved lots to match the caller's requested sequence while deduplicating by lot ID.
    /// </summary>
    /// <param name="lots">Active lots returned from the repository.</param>
    /// <param name="requested">Normalized requested IDs or codes.</param>
    /// <returns>Deduplicated list of lots ordered according to <paramref name="requested"/>.</returns>
    private static IReadOnlyList<ParkingLot> OrderLotsByRequest(
        IReadOnlyList<ParkingLot> lots,
        IReadOnlyList<string> requested)
    {
        if (requested.Count == 0)
        {
            return lots;
        }

        var byId = lots.ToDictionary(l => l.Id);
        var byCode = lots
            .GroupBy(l => l.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var ordered = new List<ParkingLot>(lots.Count);
        var emittedIds = new HashSet<Guid>();

        foreach (var key in requested)
        {
            ParkingLot? match = null;
            if (Guid.TryParse(key, out var guid))
            {
                byId.TryGetValue(guid, out match);
            }
            match ??= byCode.GetValueOrDefault(key);

            if (match != null && emittedIds.Add(match.Id))
            {
                ordered.Add(match);
            }
        }

        return ordered;
    }
}
