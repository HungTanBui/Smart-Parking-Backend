using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.Features.Grpc;

/// <summary>
/// Turns a tariff's weekly peak schedule into the plain windows sent over gRPC, so Booking and Session can bill peak
/// hours by time segment without knowing the legacy two-window fields.
/// </summary>
public static class PeakWindowProjection
{
    /// <summary>
    /// Projects <see cref="PricingTerms.EffectivePeakWindows"/> (legacy tariffs converted) into sendable windows:
    /// each window gets its own multiplier or the tariff's shared one, capped by the tariff's cap and never below 1.0,
    /// rounded to 2 decimals; empty windows and windows without days are dropped.
    /// </summary>
    /// <param name="terms">Tariff in force.</param>
    /// <returns>The windows in schedule order.</returns>
    public static IReadOnlyList<(TimeOnly Start, TimeOnly End, IReadOnlyList<int> IsoDays, decimal Multiplier)> ToMessages(
        PricingTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);

        return terms.EffectivePeakWindows
            // The "no peak hours" legacy summary is 00:00-00:00, which never matches
            .Where(w => w.Start != w.End && w.Days != PeakDays.None)
            .Select(w => (
                w.Start,
                w.End,
                PeakWindow.ToIsoDays(w.Days),
                Math.Round(
                    Math.Max(1.0m, Math.Min(w.Multiplier ?? terms.PeakMultiplier, terms.MaxDynamicMultiplier)),
                    2,
                    MidpointRounding.AwayFromZero)))
            .ToList();
    }
}
