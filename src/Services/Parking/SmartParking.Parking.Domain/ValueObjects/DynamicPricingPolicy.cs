using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Domain.ValueObjects;

/// <summary>Multiplier locked on a session at check-in, and the rule that triggered it.</summary>
public sealed record DynamicPricingDecision(decimal Multiplier, DynamicPricingReason Reason)
{
    public static readonly DynamicPricingDecision Standard = new(1.0m, DynamicPricingReason.None);
}

/// <summary>
/// Dynamic pricing of SRS 3.5.2 (US-6.2):
/// <list type="bullet">
/// <item>peak hours: entry time in one of the lot's peak windows (Monday to Friday when the tariff says so) →
/// <see cref="PricingTerms.PeakMultiplier"/>;</item>
/// <item>occupancy: the lot is "nearly full" → <see cref="PricingTerms.OccupancyMultiplier"/>. It turns on above the
/// lot's threshold and off only at or below <see cref="HysteresisPoints"/> points under it, so the price does not flip
/// with every car;</item>
/// <item>both → the higher multiplier; the result never exceeds <see cref="PricingTerms.MaxDynamicMultiplier"/>.</item>
/// </list>
/// </summary>
public static class DynamicPricingPolicy
{
    /// <summary>Threshold of the default tariff: occupancy strictly above it counts as "nearly full".</summary>
    public const int DefaultOccupancyThresholdPercent = 85;

    /// <summary>The nearly-full state clears at or below threshold − this (SRS: on above 85%, off at 80%).</summary>
    public const int HysteresisPoints = 5;

    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    /// <summary>
    /// Decides the multiplier for a vehicle entering at <paramref name="atUtc"/>.
    /// </summary>
    /// <param name="terms">Tariff in force (peak windows, multipliers and cap).</param>
    /// <param name="atUtc">Entry time in UTC; peak windows and weekdays are compared in Vietnam time.</param>
    /// <param name="nearlyFull">The lot's nearly-full state (see <see cref="NextOccupancySurge"/>).</param>
    /// <returns>The multiplier and its reason; <see cref="DynamicPricingDecision.Standard"/> when no rule raises the price.</returns>
    public static DynamicPricingDecision Evaluate(PricingTerms terms, DateTime atUtc, bool nearlyFull)
    {
        var peakMultiplier = PeakMultiplierAt(terms, atUtc) ?? 1.0m;
        var peak = peakMultiplier > 1.0m;
        var full = nearlyFull && terms.OccupancyMultiplier > 1.0m;

        var multiplier = Math.Max(peakMultiplier, full ? terms.OccupancyMultiplier : 1.0m);
        multiplier = Math.Min(multiplier, terms.MaxDynamicMultiplier);
        if (multiplier <= 1.0m)
        {
            return DynamicPricingDecision.Standard;
        }

        var reason = (peak, full) switch
        {
            (true, true) => DynamicPricingReason.PeakHourAndHighOccupancy,
            (true, false) => DynamicPricingReason.PeakHour,
            _ => DynamicPricingReason.HighOccupancy
        };
        return new DynamicPricingDecision(multiplier, reason);
    }

    /// <summary>
    /// Same as <see cref="Evaluate(PricingTerms, DateTime, bool)"/> for a lot without a remembered state: nearly full
    /// means strictly above the threshold.
    /// </summary>
    /// <param name="terms">Tariff in force.</param>
    /// <param name="atUtc">Entry time in UTC.</param>
    /// <param name="counts">Slot counts of the lot.</param>
    /// <returns>The multiplier and its reason.</returns>
    public static DynamicPricingDecision Evaluate(PricingTerms terms, DateTime atUtc, LotSlotCounts counts) =>
        Evaluate(terms, atUtc, NextOccupancySurge(false, counts, terms.OccupancyThresholdPercent));

    /// <summary>
    /// Whether <paramref name="atUtc"/> falls in one of the tariff's peak windows, on a weekday when required.
    /// </summary>
    /// <param name="terms">Tariff in force.</param>
    /// <param name="atUtc">Time to test, in UTC.</param>
    /// <returns>True during peak hours.</returns>
    public static bool IsPeakHour(PricingTerms terms, DateTime atUtc) => PeakMultiplierAt(terms, atUtc).HasValue;

    /// <summary>
    /// Peak multiplier for a vehicle entering at <paramref name="atUtc"/>: the highest multiplier of the matching
    /// windows (a window without its own multiplier uses <see cref="PricingTerms.PeakMultiplier"/>).
    /// </summary>
    /// <param name="terms">Tariff in force.</param>
    /// <param name="atUtc">Entry time in UTC.</param>
    /// <returns>The multiplier, or null outside peak hours.</returns>
    public static decimal? PeakMultiplierAt(PricingTerms terms, DateTime atUtc)
    {
        if (terms.PeakWindows is null)
        {
            return IsLegacyPeakHour(terms, atUtc) ? terms.PeakMultiplier : null;
        }

        decimal? best = null;
        foreach (var window in terms.PeakWindows)
        {
            if (!IsInWindow(window, atUtc))
            {
                continue;
            }

            var multiplier = window.Multiplier ?? terms.PeakMultiplier;
            if (best is null || multiplier > best)
            {
                best = multiplier;
            }
        }

        return best;
    }

    /// <summary>
    /// Peak windows that matter on the Vietnam calendar day of <paramref name="atUtc"/>: those starting that day, plus
    /// yesterday's window still running past midnight (it belongs to the day it started).
    /// </summary>
    /// <param name="terms">Tariff in force.</param>
    /// <param name="atUtc">Current time in UTC.</param>
    /// <returns>The windows, in schedule order.</returns>
    public static IReadOnlyList<PeakWindow> WindowsForDayOf(PricingTerms terms, DateTime atUtc)
    {
        var today = PeakWindow.DayFlag((DateTime.SpecifyKind(atUtc, DateTimeKind.Utc) + VietnamOffset).DayOfWeek);
        return terms.EffectivePeakWindows.Where(w => w.Days.HasFlag(today) || IsInWindow(w, atUtc)).ToList();
    }

    /// <summary>
    /// Whether <paramref name="atUtc"/> falls in <paramref name="window"/>. A window that crosses midnight belongs to
    /// the day it starts, so its early-morning part is checked against the previous day.
    /// </summary>
    /// <param name="window">Peak window.</param>
    /// <param name="atUtc">Time to test, in UTC.</param>
    /// <returns>True when the time is inside the window on one of its days.</returns>
    public static bool IsInWindow(PeakWindow window, DateTime atUtc)
    {
        if (window.Start == window.End)
        {
            return false;
        }

        var local = DateTime.SpecifyKind(atUtc, DateTimeKind.Utc) + VietnamOffset;
        var time = TimeOnly.FromDateTime(local);
        DayOfWeek startDay;
        if (window.Start < window.End)
        {
            if (time < window.Start || time >= window.End)
            {
                return false;
            }

            startDay = local.DayOfWeek;
        }
        else if (time >= window.Start)
        {
            startDay = local.DayOfWeek;
        }
        else if (time < window.End)
        {
            startDay = local.AddDays(-1).DayOfWeek;
        }
        else
        {
            return false;
        }

        return window.Days.HasFlag(PeakWindow.DayFlag(startDay));
    }

    /// <summary>
    /// Peak check of tariffs saved before the weekly schedule: two windows sharing one weekdays flag, checked on
    /// the entry day.
    /// </summary>
    /// <param name="terms">Tariff without a weekly schedule.</param>
    /// <param name="atUtc">Entry time in UTC.</param>
    /// <returns>True during one of the two legacy windows.</returns>
    private static bool IsLegacyPeakHour(PricingTerms terms, DateTime atUtc)
    {
        var local = DateTime.SpecifyKind(atUtc, DateTimeKind.Utc) + VietnamOffset;
        if (terms.PeakWeekdaysOnly && local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return false;
        }

        return IsInPeakWindow(terms.PeakStart, terms.PeakEnd, atUtc)
            || (terms.SecondPeakStart is { } start && terms.SecondPeakEnd is { } end && IsInPeakWindow(start, end, atUtc));
    }

    /// <summary>
    /// Whether the Vietnam wall-clock time of <paramref name="atUtc"/> is in [start, end). A window whose end is before
    /// its start crosses midnight; an empty window (start = end) never matches.
    /// </summary>
    /// <param name="start">Local start of the window.</param>
    /// <param name="end">Local end of the window (exclusive).</param>
    /// <param name="atUtc">Time to test, in UTC.</param>
    /// <returns>True when the time falls inside the window.</returns>
    public static bool IsInPeakWindow(TimeOnly start, TimeOnly end, DateTime atUtc)
    {
        var local = TimeOnly.FromDateTime(DateTime.SpecifyKind(atUtc, DateTimeKind.Utc) + VietnamOffset);
        if (start == end)
        {
            return false;
        }

        return start < end
            ? local >= start && local < end
            : local >= start || local < end;
    }

    /// <summary>
    /// Next nearly-full state of a lot: an inactive lot turns on strictly above <paramref name="thresholdPercent"/>;
    /// an active lot stays on until occupancy drops to <paramref name="thresholdPercent"/> − <see cref="HysteresisPoints"/>
    /// or below.
    /// </summary>
    /// <param name="wasActive">State remembered for the lot.</param>
    /// <param name="counts">Current slot counts of the lot.</param>
    /// <param name="thresholdPercent">The lot's threshold.</param>
    /// <returns>The new state.</returns>
    public static bool NextOccupancySurge(bool wasActive, LotSlotCounts counts, int thresholdPercent) =>
        IsHighOccupancy(counts, wasActive ? thresholdPercent - HysteresisPoints : thresholdPercent);

    /// <summary>
    /// Whether more than <paramref name="thresholdPercent"/>% of the usable slots are occupied or reserved. Slots
    /// under maintenance or unavailable cannot take a car, so they are left out of the total.
    /// </summary>
    /// <param name="counts">Slot counts of the lot.</param>
    /// <param name="thresholdPercent">Occupancy must be strictly above it.</param>
    /// <returns>True when above; false for a lot with no usable slot.</returns>
    public static bool IsHighOccupancy(LotSlotCounts counts, int thresholdPercent = DefaultOccupancyThresholdPercent)
    {
        var usable = UsableSlots(counts);
        if (usable <= 0)
        {
            return false;
        }

        // Integer comparison avoids rounding at the threshold boundary
        return (counts.Occupied + counts.Reserved) * 100L > (long)thresholdPercent * usable;
    }

    /// <summary>
    /// Occupied + reserved share of the usable slots, in percent with one decimal (the figure shown to customers).
    /// </summary>
    /// <param name="counts">Slot counts of the lot.</param>
    /// <returns>The rate; 0 for a lot with no usable slot.</returns>
    public static double UsableOccupancyRate(LotSlotCounts counts)
    {
        var usable = UsableSlots(counts);
        return usable <= 0 ? 0 : Math.Round((counts.Occupied + counts.Reserved) * 100.0 / usable, 1);
    }

    private static int UsableSlots(LotSlotCounts counts) => counts.Total - counts.Maintenance - counts.Unavailable;
}
