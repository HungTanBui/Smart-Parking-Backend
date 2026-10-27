namespace SmartParking.Session.Domain.ValueObjects;

/// <summary>
/// Snapshot of the parking lot tariff locked at vehicle entry time (BR-PAY-05).
/// </summary>
public sealed record SessionPricingSnapshot(
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPriceVnd,
    long HourlyPriceVnd,
    long OvernightFeeVnd)
{
    public static readonly SessionPricingSnapshot Default = new(
        GraceMinutes: 15,
        RoundingMinutes: 15,
        FirstBlockMinutes: 90,
        FirstBlockPriceVnd: 30_000,
        HourlyPriceVnd: 10_000,
        OvernightFeeVnd: 50_000);
}

/// <summary>
/// Pure domain fee calculator per SRS 3.5.1.
/// </summary>
public static class SessionFeeCalculator
{
    /// <summary>
    /// Computes parking duration, total fee in VND, and human-readable duration string according to SRS 3.5.1 pricing rules.
    /// </summary>
    /// <param name="entryTimeUtc">The UTC timestamp when the vehicle entered.</param>
    /// <param name="exitTimeUtc">The UTC timestamp when the vehicle exited.</param>
    /// <param name="pricing">The pricing terms snapshot locked at entry time.</param>
    /// <returns>A tuple containing total duration in minutes, total fee in VND, and formatted duration string (e.g. '01h 30m').</returns>
    public static (int TotalMinutes, long FeeVnd, string FormattedDuration) Calculate(
        DateTime entryTimeUtc,
        DateTime exitTimeUtc,
        SessionPricingSnapshot pricing)
    {
        var rawMinutes = (int)Math.Max(1, Math.Ceiling((exitTimeUtc - entryTimeUtc).TotalMinutes));
        var hours = rawMinutes / 60;
        var mins = rawMinutes % 60;
        var formattedDuration = $"{hours:D2}h {mins:D2}m";

        if (rawMinutes <= pricing.GraceMinutes)
        {
            return (rawMinutes, 0, formattedDuration);
        }

        var rounding = pricing.RoundingMinutes > 0 ? pricing.RoundingMinutes : 15;
        var roundedMinutes = (int)(Math.Ceiling(rawMinutes / (double)rounding) * rounding);

        var firstBlockMins = pricing.FirstBlockMinutes > 0 ? pricing.FirstBlockMinutes : 90;
        var firstBlockPrice = pricing.FirstBlockPriceVnd > 0 ? pricing.FirstBlockPriceVnd : 30_000;
        var hourlyPrice = pricing.HourlyPriceVnd > 0 ? pricing.HourlyPriceVnd : 10_000;

        if (roundedMinutes <= firstBlockMins)
        {
            return (rawMinutes, firstBlockPrice, formattedDuration);
        }

        if (roundedMinutes <= 1440)
        {
            var extraHours = (long)Math.Ceiling((roundedMinutes - firstBlockMins) / 60.0);
            var fee = firstBlockPrice + extraHours * hourlyPrice;
            return (rawMinutes, fee, formattedDuration);
        }

        // Beyond 24 hours: 24h fee + 75,000 VND per 12h (720 min) block
        var fee24h = firstBlockPrice + (long)Math.Ceiling((1440 - firstBlockMins) / 60.0) * hourlyPrice;
        var extra12hBlocks = (long)Math.Ceiling((roundedMinutes - 1440) / 720.0);
        var totalFee = fee24h + extra12hBlocks * 75_000;
        return (rawMinutes, totalFee, formattedDuration);
    }
}
