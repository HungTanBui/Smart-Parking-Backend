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
/// <item>the result never exceeds <see cref="PricingTerms.MaxDynamicMultiplier"/>.</item>
/// </list>
/// How full the lot is no longer changes the price (team decision 25/11: the occupancy surcharge was removed).
/// </summary>
public static class DynamicPricingPolicy
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    /// <summary>
    /// Decides the multiplier for a vehicle entering at <paramref name="atUtc"/>.
    /// </summary>
    /// <param name="terms">Tariff in force (peak windows, multipliers and cap).</param>
    /// <param name="atUtc">Entry time in UTC; peak windows and weekdays are compared in Vietnam time.</param>
    /// <returns>The multiplier and its reason; <see cref="DynamicPricingDecision.Standard"/> outside peak hours.</returns>
    public static DynamicPricingDecision Evaluate(PricingTerms terms, DateTime atUtc)
    {
        var multiplier = Math.Min(PeakMultiplierAt(terms, atUtc) ?? 1.0m, terms.MaxDynamicMultiplier);
        return multiplier <= 1.0m
            ? DynamicPricingDecision.Standard
            : new DynamicPricingDecision(multiplier, DynamicPricingReason.PeakHour);
    }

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
