namespace SmartParking.Session.Domain.ValueObjects;

/// <summary>
/// Snapshot of the parking lot tariff locked at vehicle entry time (BR-PAY-05).
/// <see cref="DynamicMultiplier"/> is the dynamic price factor decided by Parking at check-in (US-6.2), 1.0 = normal price.
/// </summary>
public sealed record SessionPricingSnapshot(
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPriceVnd,
    long HourlyPriceVnd,
    long OvernightFeeVnd,
    int ExtendedBlockMinutes = 720,
    long ExtendedBlockPriceVnd = 75_000,
    string OvernightStart = "22:00",
    string OvernightEnd = "06:00",
    decimal DynamicMultiplier = 1.0m)
{
    public static readonly SessionPricingSnapshot Default = new(
        GraceMinutes: 15,
        RoundingMinutes: 15,
        FirstBlockMinutes: 90,
        FirstBlockPriceVnd: 30_000,
        HourlyPriceVnd: 10_000,
        OvernightFeeVnd: 50_000,
        ExtendedBlockMinutes: 720,
        ExtendedBlockPriceVnd: 75_000,
        OvernightStart: "22:00",
        OvernightEnd: "06:00",
        DynamicMultiplier: 1.0m);
}

/// <summary>
/// Pure domain fee calculator per SRS 3.5.1.
/// </summary>
public static class SessionFeeCalculator
{
    /// <summary>
    /// Computes parking duration, total fee in VND, and human-readable duration string according to SRS 3.5.1 pricing rules.
    /// A price of 0 is a valid free tariff set by the lot owner; only negative prices and non-positive minute settings
    /// fall back to the default tariff. A dynamic multiplier above 1.0 scales the time-based fee (first block, hours,
    /// extended blocks) and rounds it up to a multiple of 1 000 VND; the overnight fee is never scaled.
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
        var detail = CalculateDetailed(entryTimeUtc, exitTimeUtc, pricing);
        return (detail.TotalMinutes, detail.FeeVnd, detail.FormattedDuration);
    }

    /// <summary>
    /// Same calculation as <see cref="Calculate"/>, with each part of the fee so a quote can be explained
    /// ("first 90 min + 1 hour + 1 night"). <see cref="Calculate"/> delegates here, so both always agree.
    /// </summary>
    /// <param name="entryTimeUtc">The UTC timestamp when the vehicle entered.</param>
    /// <param name="exitTimeUtc">The UTC timestamp when the vehicle exited.</param>
    /// <param name="pricing">The pricing terms snapshot locked at entry time.</param>
    /// <returns>The fee and its parts.</returns>
    public static SessionFeeBreakdown CalculateDetailed(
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
            return SessionFeeBreakdown.Free(rawMinutes, formattedDuration);
        }

        var rounding = pricing.RoundingMinutes > 0 ? pricing.RoundingMinutes : 15;
        var roundedMinutes = (int)(Math.Ceiling(rawMinutes / (double)rounding) * rounding);

        // Minute settings must stay positive (they divide); prices may be 0 because the pricing API allows a free tariff.
        var firstBlockMins = pricing.FirstBlockMinutes > 0 ? pricing.FirstBlockMinutes : 90;
        var firstBlockPrice = pricing.FirstBlockPriceVnd >= 0 ? pricing.FirstBlockPriceVnd : 30_000;
        var hourlyPrice = pricing.HourlyPriceVnd >= 0 ? pricing.HourlyPriceVnd : 10_000;
        var extendedBlockMins = pricing.ExtendedBlockMinutes > 0 ? pricing.ExtendedBlockMinutes : 720;
        var extendedBlockPrice = pricing.ExtendedBlockPriceVnd >= 0 ? pricing.ExtendedBlockPriceVnd : 75_000;
        var overnightFee = pricing.OvernightFeeVnd >= 0 ? pricing.OvernightFeeVnd : 50_000;

        long extraHours = 0;
        long extendedBlocks = 0;
        // Same branch order as before the split: within the first block wins even when that block is longer than 24h
        if (roundedMinutes <= firstBlockMins)
        {
        }
        else if (roundedMinutes <= 1440)
        {
            extraHours = (long)Math.Ceiling((roundedMinutes - firstBlockMins) / 60.0);
        }
        else
        {
            // Beyond 24 hours: 24h fee + extendedBlockPrice per extendedBlockMins block
            extraHours = (long)Math.Ceiling((1440 - firstBlockMins) / 60.0);
            extendedBlocks = (long)Math.Ceiling((roundedMinutes - 1440) / (double)extendedBlockMins);
        }

        var hourlyFee = extraHours * hourlyPrice;
        var extendedFee = extendedBlocks * extendedBlockPrice;
        var baseDurationFee = firstBlockPrice + hourlyFee + extendedFee;
        var timeFee = ApplyDynamicMultiplier(baseDurationFee, pricing.DynamicMultiplier);

        // Overnight surcharge for parking durations intersecting overnight windows (e.g. 22:00 to 06:00 Vietnam time)
        var overnightCount = CountOvernightPeriods(entryTimeUtc, exitTimeUtc, pricing.OvernightStart, pricing.OvernightEnd);
        var overnightTotal = overnightCount * overnightFee;

        return new SessionFeeBreakdown(
            TotalMinutes: rawMinutes,
            BilledMinutes: roundedMinutes,
            FormattedDuration: formattedDuration,
            GraceApplied: false,
            FirstBlockFeeVnd: firstBlockPrice,
            ExtraHours: extraHours,
            HourlyFeeVnd: hourlyFee,
            ExtendedBlocks: extendedBlocks,
            ExtendedFeeVnd: extendedFee,
            BaseFeeVnd: baseDurationFee,
            DynamicMultiplier: pricing.DynamicMultiplier > 1.0m ? pricing.DynamicMultiplier : 1.0m,
            TimeFeeVnd: timeFee,
            OvernightPeriods: overnightCount,
            OvernightFeeVnd: overnightTotal,
            FeeVnd: timeFee + overnightTotal);
    }

    /// <summary>
    /// Scales a time-based fee by the dynamic multiplier and rounds it up to a multiple of 1 000 VND.
    /// </summary>
    /// <param name="feeVnd">Time-based fee before dynamic pricing.</param>
    /// <param name="multiplier">Multiplier locked at check-in; 1.0 or less leaves the fee unchanged.</param>
    /// <returns>The scaled fee in whole VND.</returns>
    public static long ApplyDynamicMultiplier(long feeVnd, decimal multiplier)
    {
        if (multiplier <= 1.0m || feeVnd <= 0)
        {
            return feeVnd;
        }

        // Round up to 1 000 VND so the customer never sees amounts such as 45 500 VND
        return (long)(Math.Ceiling(feeVnd * multiplier / 1000m) * 1000m);
    }

    /// <summary>
    /// Counts the number of overnight windows (local Vietnam time UTC+7) that the parking duration intersects.
    /// </summary>
    /// <param name="entryTimeUtc">The UTC timestamp when the vehicle entered.</param>
    /// <param name="exitTimeUtc">The UTC timestamp when the vehicle exited.</param>
    /// <param name="overnightStartStr">Overnight start time string in "HH:mm" format (e.g. "22:00").</param>
    /// <param name="overnightEndStr">Overnight end time string in "HH:mm" format (e.g. "06:00").</param>
    /// <returns>The number of distinct overnight periods that overlap with the parking duration.</returns>
    public static int CountOvernightPeriods(
        DateTime entryTimeUtc,
        DateTime exitTimeUtc,
        string? overnightStartStr,
        string? overnightEndStr)
    {
        if (exitTimeUtc <= entryTimeUtc)
        {
            return 0;
        }

        if (!TimeOnly.TryParse(overnightStartStr, out var startTime))
        {
            startTime = new TimeOnly(22, 0);
        }

        if (!TimeOnly.TryParse(overnightEndStr, out var endTime))
        {
            endTime = new TimeOnly(6, 0);
        }

        var entryVn = entryTimeUtc.AddHours(7);
        var exitVn = exitTimeUtc.AddHours(7);

        var count = 0;
        var minDate = DateOnly.FromDateTime(entryVn).AddDays(-1);
        var maxDate = DateOnly.FromDateTime(exitVn);

        for (var date = minDate; date <= maxDate; date = date.AddDays(1))
        {
            DateTime windowStart;
            DateTime windowEnd;

            if (startTime > endTime)
            {
                windowStart = date.ToDateTime(startTime);
                windowEnd = date.AddDays(1).ToDateTime(endTime);
            }
            else
            {
                windowStart = date.ToDateTime(startTime);
                windowEnd = date.ToDateTime(endTime);
            }

            var overlapStart = entryVn > windowStart ? entryVn : windowStart;
            var overlapEnd = exitVn < windowEnd ? exitVn : windowEnd;

            if (overlapEnd > overlapStart)
            {
                count++;
            }
        }

        return count;
    }
}

/// <summary>
/// Parts of a parking fee computed by <see cref="SessionFeeCalculator.CalculateDetailed"/> (money in whole VND).
/// <see cref="BaseFeeVnd"/> = first block + hours + extended blocks before dynamic pricing; <see cref="TimeFeeVnd"/> is
/// that amount after <see cref="DynamicMultiplier"/>; <see cref="FeeVnd"/> = time fee + overnight fee.
/// </summary>
public sealed record SessionFeeBreakdown(
    int TotalMinutes,
    int BilledMinutes,
    string FormattedDuration,
    bool GraceApplied,
    long FirstBlockFeeVnd,
    long ExtraHours,
    long HourlyFeeVnd,
    long ExtendedBlocks,
    long ExtendedFeeVnd,
    long BaseFeeVnd,
    decimal DynamicMultiplier,
    long TimeFeeVnd,
    int OvernightPeriods,
    long OvernightFeeVnd,
    long FeeVnd)
{
    /// <summary>A stay within the grace period: nothing is charged.</summary>
    /// <param name="totalMinutes">Parked minutes.</param>
    /// <param name="formattedDuration">Duration such as '00h 10m'.</param>
    /// <returns>A breakdown with every amount at 0.</returns>
    public static SessionFeeBreakdown Free(int totalMinutes, string formattedDuration) =>
        new(totalMinutes, totalMinutes, formattedDuration, GraceApplied: true, 0, 0, 0, 0, 0, 0, 1.0m, 0, 0, 0, 0);
}
