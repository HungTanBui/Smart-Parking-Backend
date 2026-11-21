using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;
using SmartParking.Shared.Pricing;

namespace SmartParking.Booking.Application.Features.Reservations.Common;

/// <summary>
/// The one pricing function of an hourly booking, used by both the quote and the create handler so the price shown is
/// always the price charged.
/// </summary>
public static class ReservationPricing
{
    /// <summary>
    /// Prices an hourly booking on [startUtc, endUtc) with the lot's tariff and weekly peak schedule: no grace, no
    /// nearly-full surcharge (unknown in advance), peak hours billed by time segment.
    /// </summary>
    /// <param name="gateway">Parking gateway giving the tariff and schedule.</param>
    /// <param name="parkingLotId">Lot.</param>
    /// <param name="startUtc">Booking start, UTC.</param>
    /// <param name="endUtc">Booking end, UTC.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The terms used and the fee breakdown.</returns>
    public static async Task<(PricingTerms Terms, FeeBreakdown Fee)> PriceHourlyAsync(
        IParkingSlotGateway gateway, Guid parkingLotId, DateTime startUtc, DateTime endUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        var terms = await gateway.GetLotPricingAsync(parkingLotId, ct);
        return (terms, ReservationFeeCalculator.CalculateDetailed(startUtc, endUtc, terms));
    }
}
