using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Application.Features.Pricing.Common;

/// <summary>
/// Picks the tariff version in force at a given time: the latest EffectiveFrom ≤ T, then the highest version.
/// Booking / Payment must use the time the session started or the booking was made, so a price change
/// never affects sessions already in progress (BR-PAY-05).
/// </summary>
public static class PricingResolver
{
    public static LotPricingPolicy? EffectiveAt(IEnumerable<LotPricingPolicy> versions, DateTime atUtc)
    {
        var at = atUtc.Kind == DateTimeKind.Local ? atUtc.ToUniversalTime() : atUtc;
        return versions
            .Where(v => v.EffectiveFrom <= at)
            .OrderByDescending(v => v.EffectiveFrom)
            .ThenByDescending(v => v.Version)
            .FirstOrDefault();
    }
}
