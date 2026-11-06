using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.Features.Pricing;

/// <summary>
/// Keeps each lot's dynamic pricing nearly-full state (SRS 3.5.2 hysteresis) up to date. Check-in refreshes the lot it
/// prices; a background worker refreshes every lot periodically so drops between check-ins are not missed.
/// </summary>
public class OccupancySurgeTracker
{
    private readonly IParkingLotRepository _lots;
    private readonly IParkingSlotRepository _slots;
    private readonly ILotPricingRepository _pricing;

    public OccupancySurgeTracker(IParkingLotRepository lots, IParkingSlotRepository slots, ILotPricingRepository pricing)
    {
        _lots = lots;
        _slots = slots;
        _pricing = pricing;
    }

    /// <summary>
    /// Computes a lot's next nearly-full state and stores it when it changed.
    /// </summary>
    /// <param name="lotId">Lot id.</param>
    /// <param name="wasActive">State stored for the lot.</param>
    /// <param name="terms">Tariff in force (threshold).</param>
    /// <param name="counts">Current slot counts of the lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The new state.</returns>
    public async Task<bool> RefreshAsync(
        Guid lotId, bool wasActive, PricingTerms terms, LotSlotCounts counts, CancellationToken cancellationToken)
    {
        var next = DynamicPricingPolicy.NextOccupancySurge(wasActive, counts, terms.OccupancyThresholdPercent);
        if (next != wasActive)
        {
            await _lots.SetOccupancySurgeAsync(lotId, next, cancellationToken);
        }

        return next;
    }

    /// <summary>
    /// Refreshes the nearly-full state of every active lot.
    /// </summary>
    /// <param name="nowUtc">Current time (selects the tariff in force).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of lots whose state changed.</returns>
    public async Task<int> RefreshAllAsync(DateTime nowUtc, CancellationToken cancellationToken)
    {
        var states = await _lots.GetOccupancySurgeStatesAsync(cancellationToken);
        if (states.Count == 0)
        {
            return 0;
        }

        var ids = states.Keys.ToList();
        var counts = await _slots.GetStatusCountsByLotsAsync(ids, cancellationToken);
        var policies = await _pricing.GetEffectivePoliciesByLotsAsync(ids, nowUtc, cancellationToken);

        var changed = 0;
        foreach (var (lotId, wasActive) in states)
        {
            var terms = policies.TryGetValue(lotId, out var policy) ? policy.Terms : PricingTerms.Default;
            var next = await RefreshAsync(lotId, wasActive, terms, counts.GetValueOrDefault(lotId) ?? LotSlotCounts.Empty, cancellationToken);
            if (next != wasActive)
            {
                changed++;
            }
        }

        return changed;
    }
}
