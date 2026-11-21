using SmartParking.Shared.Pricing;

namespace SmartParking.Booking.Domain.ValueObjects;

/// <summary>
/// Domain service calculating 100% reservation parking fees according to the pricing policy. A thin layer over the
/// shared <see cref="SegmentedFeeCalculator"/>: no grace, no nearly-full surcharge, peak hours billed by time segment.
/// </summary>
public static class ReservationFeeCalculator
{
    /// <summary>
    /// Calculates 100% reservation parking fees based on duration and pricing terms.
    /// </summary>
    /// <param name="startTimeUtc">Start time in UTC.</param>
    /// <param name="endTimeUtc">End time in UTC.</param>
    /// <param name="pricing">The pricing terms (tariff and weekly peak schedule).</param>
    /// <returns>Tuple of total minutes, total amount in VND (peak surcharge included), and formatted duration.</returns>
    public static (int TotalMinutes, long TotalAmount, string FormattedDuration) Calculate(
        DateTime startTimeUtc,
        DateTime endTimeUtc,
        PricingTerms pricing)
    {
        var fee = CalculateDetailed(startTimeUtc, endTimeUtc, pricing);
        return (fee.RawMinutes, fee.Total, SegmentedFeeCalculator.FormatDuration(fee.RawMinutes));
    }

    /// <summary>
    /// Calculates the reservation fee with its parts: base fee, peak surcharge by time segment and its display lines,
    /// overnight fee. A price of 0 is a free lot and stays 0 (Q7); only negative prices fall back to the defaults.
    /// </summary>
    /// <param name="startTimeUtc">Start time in UTC.</param>
    /// <param name="endTimeUtc">End time in UTC.</param>
    /// <param name="pricing">The pricing terms (tariff and weekly peak schedule).</param>
    /// <returns>The fee breakdown; all amounts 0 when the end is not after the start.</returns>
    public static FeeBreakdown CalculateDetailed(DateTime startTimeUtc, DateTime endTimeUtc, PricingTerms pricing)
    {
        ArgumentNullException.ThrowIfNull(pricing);
        return SegmentedFeeCalculator.Calculate(
            startTimeUtc, endTimeUtc, ToTariff(pricing), pricing.PeakWindows, 1.0m, pricing.MaxDynamicMultiplier);
    }

    /// <summary>
    /// Counts overnight window intersections based on Vietnam wall-clock time (UTC+7).
    /// </summary>
    /// <param name="startTimeUtc">Start time in UTC.</param>
    /// <param name="endTimeUtc">End time in UTC.</param>
    /// <param name="overnightStart">Overnight start time.</param>
    /// <param name="overnightEnd">Overnight end time.</param>
    /// <returns>Count of overnight periods intersected.</returns>
    public static int CountOvernightPeriods(
        DateTime startTimeUtc,
        DateTime endTimeUtc,
        TimeOnly overnightStart,
        TimeOnly overnightEnd) =>
        SegmentedFeeCalculator.CountOvernightPeriods(startTimeUtc, endTimeUtc, overnightStart, overnightEnd);

    /// <summary>
    /// Maps Booking's pricing terms to the shared tariff. A booking never has the grace period: it is paid in advance.
    /// </summary>
    /// <param name="pricing">Pricing terms.</param>
    /// <returns>The shared tariff with grace off.</returns>
    private static TariffSpec ToTariff(PricingTerms pricing) => new(
        GraceEnabled: false,
        GraceMinutes: pricing.GraceMinutes,
        RoundingMinutes: pricing.RoundingMinutes,
        FirstBlockMinutes: pricing.FirstBlockMinutes,
        FirstBlockPrice: pricing.FirstBlockPrice,
        HourlyPrice: pricing.HourlyPrice,
        ExtendedBlockMinutes: pricing.ExtendedBlockMinutes,
        ExtendedBlockPrice: pricing.ExtendedBlockPrice,
        OvernightFee: pricing.OvernightFee,
        OvernightStart: pricing.OvernightStart,
        OvernightEnd: pricing.OvernightEnd);
}
