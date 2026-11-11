namespace SmartParking.Booking.Domain.ValueObjects;

/// <summary>
/// Domain service calculating 100% reservation parking fees according to the pricing policy.
/// </summary>
public static class ReservationFeeCalculator
{
    /// <summary>
    /// Calculates 100% reservation parking fees based on duration and pricing terms.
    /// </summary>
    /// <param name="startTimeUtc">Start time in UTC.</param>
    /// <param name="endTimeUtc">End time in UTC.</param>
    /// <param name="pricing">The pricing terms.</param>
    /// <returns>Tuple of total minutes, total amount in VND, and formatted duration.</returns>
    public static (int TotalMinutes, long TotalAmount, string FormattedDuration) Calculate(
        DateTime startTimeUtc,
        DateTime endTimeUtc,
        PricingTerms pricing)
    {
        if (endTimeUtc <= startTimeUtc)
        {
            return (0, 0, "00h 00m");
        }

        var rawMinutes = (int)Math.Max(1, Math.Ceiling((endTimeUtc - startTimeUtc).TotalMinutes));
        var hours = rawMinutes / 60;
        var mins = rawMinutes % 60;
        var formattedDuration = $"{hours:D2}h {mins:D2}m";

        var rounding = pricing.RoundingMinutes > 0 ? pricing.RoundingMinutes : 15;
        var roundedMinutes = (int)(Math.Ceiling(rawMinutes / (double)rounding) * rounding);

        var firstBlockMins = pricing.FirstBlockMinutes > 0 ? pricing.FirstBlockMinutes : 90;
        var firstBlockPrice = pricing.FirstBlockPrice > 0 ? pricing.FirstBlockPrice : 30_000;
        var hourlyPrice = pricing.HourlyPrice > 0 ? pricing.HourlyPrice : 10_000;
        var extendedBlockMins = pricing.ExtendedBlockMinutes > 0 ? pricing.ExtendedBlockMinutes : 720;
        var extendedBlockPrice = pricing.ExtendedBlockPrice > 0 ? pricing.ExtendedBlockPrice : 75_000;
        var overnightFee = pricing.OvernightFee >= 0 ? pricing.OvernightFee : 50_000;

        long baseDurationFee;
        if (roundedMinutes <= firstBlockMins)
        {
            baseDurationFee = firstBlockPrice;
        }
        else if (roundedMinutes <= 1440)
        {
            var extraHours = (long)Math.Ceiling((roundedMinutes - firstBlockMins) / 60.0);
            baseDurationFee = firstBlockPrice + extraHours * hourlyPrice;
        }
        else
        {
            var fee24h = firstBlockPrice + (long)Math.Ceiling((1440 - firstBlockMins) / 60.0) * hourlyPrice;
            var extraBlocks = (long)Math.Ceiling((roundedMinutes - 1440) / (double)extendedBlockMins);
            baseDurationFee = fee24h + extraBlocks * extendedBlockPrice;
        }

        var overnightCount = CountOvernightPeriods(startTimeUtc, endTimeUtc, pricing.OvernightStart, pricing.OvernightEnd);
        var totalAmount = baseDurationFee + (overnightCount * overnightFee);

        return (rawMinutes, totalAmount, formattedDuration);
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
        TimeOnly overnightEnd)
    {
        if (endTimeUtc <= startTimeUtc)
        {
            return 0;
        }

        var startVn = startTimeUtc.AddHours(7);
        var endVn = endTimeUtc.AddHours(7);

        var count = 0;
        var minDate = DateOnly.FromDateTime(startVn).AddDays(-1);
        var maxDate = DateOnly.FromDateTime(endVn);

        for (var date = minDate; date <= maxDate; date = date.AddDays(1))
        {
            DateTime windowStart;
            DateTime windowEnd;

            if (overnightStart > overnightEnd)
            {
                windowStart = date.ToDateTime(overnightStart);
                windowEnd = date.AddDays(1).ToDateTime(overnightEnd);
            }
            else
            {
                windowStart = date.ToDateTime(overnightStart);
                windowEnd = date.ToDateTime(overnightEnd);
            }

            if (startVn < windowEnd && endVn > windowStart)
            {
                count++;
            }
        }

        return count;
    }
}
