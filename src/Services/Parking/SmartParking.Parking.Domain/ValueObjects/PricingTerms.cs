using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.ValueObjects;

/// <summary>
/// Tariff parameters of SRS 3.5.1 (money in whole VND). Overnight and peak times are local (Vietnam) wall-clock times.
/// Dynamic pricing (SRS 3.5.2, US-6.2): entering in a peak window [PeakStart, PeakEnd) or [SecondPeakStart, SecondPeakEnd)
/// — Monday to Friday only when <see cref="PeakWeekdaysOnly"/> — applies <see cref="PeakMultiplier"/>; a lot that is
/// nearly full (above <see cref="OccupancyThresholdPercent"/>, released at 5 points below) applies
/// <see cref="OccupancyMultiplier"/>. Both active = the higher one; never above <see cref="MaxDynamicMultiplier"/>.
/// </summary>
/// <param name="GraceMinutes">Free minutes after entry before any fee.</param>
/// <param name="RoundingMinutes">Billing rounds the stay up to this many minutes.</param>
/// <param name="FirstBlockMinutes">Length of the first billing block, in minutes.</param>
/// <param name="FirstBlockPrice">Price of the first block, whole VND.</param>
/// <param name="HourlyPrice">Price of each hour after the first block, whole VND.</param>
/// <param name="ExtendedBlockMinutes">Block length for stays beyond 24 hours, in minutes.</param>
/// <param name="ExtendedBlockPrice">Price of each extended block, whole VND.</param>
/// <param name="OvernightFee">Flat overnight fee, whole VND.</param>
/// <param name="OvernightStart">Local start of the overnight period.</param>
/// <param name="OvernightEnd">Local end of the overnight period.</param>
/// <param name="MonthlyFee">Monthly pass price, whole VND.</param>
/// <param name="MaxDynamicMultiplier">Upper bound of any dynamic multiplier.</param>
/// <param name="PeakStart">Local start of the first legacy peak window.</param>
/// <param name="PeakEnd">Local end of the first legacy peak window.</param>
/// <param name="OccupancyThresholdPercent">Occupancy percentage above which the lot counts as nearly full.</param>
/// <param name="SecondPeakStart">Local start of the second legacy peak window; null when there is none.</param>
/// <param name="SecondPeakEnd">Local end of the second legacy peak window; null when there is none.</param>
/// <param name="PeakWeekdaysOnly">Whether the legacy peak windows apply Monday to Friday only.</param>
/// <param name="PeakMultiplier">Shared peak multiplier, used by windows without their own one.</param>
/// <param name="OccupancyMultiplier">Multiplier applied while the lot is nearly full.</param>
public sealed record PricingTerms(
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPrice,
    long HourlyPrice,
    int ExtendedBlockMinutes,
    long ExtendedBlockPrice,
    long OvernightFee,
    TimeOnly OvernightStart,
    TimeOnly OvernightEnd,
    long MonthlyFee,
    decimal MaxDynamicMultiplier,
    TimeOnly PeakStart,
    TimeOnly PeakEnd,
    int OccupancyThresholdPercent,
    TimeOnly? SecondPeakStart,
    TimeOnly? SecondPeakEnd,
    bool PeakWeekdaysOnly,
    decimal PeakMultiplier,
    decimal OccupancyMultiplier)
{
    /// <summary>
    /// Default tariff of SRS 3.5.1 / 3.5.2: 15 min grace, 15 min rounding, first 90 min 30.000đ, then 10.000đ/hour,
    /// beyond 24h 75.000đ per 12h block, overnight 22:00–06:00 50.000đ, monthly 1.600.000đ; peak hours 07:00–09:00 and
    /// 17:00–19:00 Monday to Friday at ×1.2, more than 85% full at ×1.3, capped at ×1.5.
    /// </summary>
    public static readonly PricingTerms Default = new(
        GraceMinutes: 15,
        RoundingMinutes: 15,
        FirstBlockMinutes: 90,
        FirstBlockPrice: 30_000,
        HourlyPrice: 10_000,
        ExtendedBlockMinutes: 720,
        ExtendedBlockPrice: 75_000,
        OvernightFee: 50_000,
        OvernightStart: new TimeOnly(22, 0),
        OvernightEnd: new TimeOnly(6, 0),
        MonthlyFee: 1_600_000,
        MaxDynamicMultiplier: 1.5m,
        PeakStart: new TimeOnly(7, 0),
        PeakEnd: new TimeOnly(9, 0),
        OccupancyThresholdPercent: 85,
        SecondPeakStart: new TimeOnly(17, 0),
        SecondPeakEnd: new TimeOnly(19, 0),
        PeakWeekdaysOnly: true,
        PeakMultiplier: 1.2m,
        OccupancyMultiplier: 1.3m);

    /// <summary>
    /// Weekly peak-hour schedule. Null for tariffs saved before the schedule existed: those keep evaluating the two
    /// windows and <see cref="PeakWeekdaysOnly"/> exactly as before, so no lot changes price on upgrade.
    /// An empty list means no peak hours.
    /// </summary>
    public IReadOnlyList<PeakWindow>? PeakWindows { get; init; }

    /// <summary>
    /// The schedule to show and edit: <see cref="PeakWindows"/>, or the two legacy windows when it is not set.
    /// </summary>
    public IReadOnlyList<PeakWindow> EffectivePeakWindows => PeakWindows ?? LegacyWindows();

    /// <summary>
    /// Copy whose legacy columns summarise the schedule (first two windows; weekdays-only when every window is), so
    /// readers that only know those fields still see something sensible.
    /// </summary>
    /// <returns>The terms with the summary columns filled in; unchanged when there is no schedule.</returns>
    public PricingTerms WithLegacySummary()
    {
        if (PeakWindows is null)
        {
            return this;
        }

        var first = PeakWindows.ElementAtOrDefault(0);
        var second = PeakWindows.ElementAtOrDefault(1);
        return this with
        {
            // An empty window (start = end) never matches, which is what "no peak hours" needs.
            PeakStart = first?.Start ?? TimeOnly.MinValue,
            PeakEnd = first?.End ?? TimeOnly.MinValue,
            SecondPeakStart = second?.Start,
            SecondPeakEnd = second?.End,
            PeakWeekdaysOnly = PeakWindows.Count > 0 && PeakWindows.All(w => (w.Days & PeakDays.Weekend) == PeakDays.None)
        };
    }

    /// <summary>
    /// Whether both tariffs charge exactly the same: every price, time and multiplier, and the same peak schedule in
    /// any order (a legacy two-window tariff equals the schedule it stands for).
    /// </summary>
    /// <param name="other">Tariff to compare with.</param>
    /// <returns>True when nothing would change for a customer.</returns>
    public bool HasSameTariffAs(PricingTerms other)
    {
        /// <summary>Copy without anything about peak hours, to compare the other fields.</summary>
        /// <param name="t">Tariff.</param>
        /// <returns>The tariff with neutral peak fields.</returns>
        static PricingTerms WithoutPeak(PricingTerms t) => t with
        {
            PeakWindows = null,
            PeakStart = TimeOnly.MinValue,
            PeakEnd = TimeOnly.MinValue,
            SecondPeakStart = null,
            SecondPeakEnd = null,
            PeakWeekdaysOnly = false
        };

        /// <summary>Schedule in a fixed order, so the order the manager entered windows does not matter.</summary>
        /// <param name="t">Tariff.</param>
        /// <returns>Windows sorted by start, end, days and multiplier.</returns>
        static IEnumerable<PeakWindow> Sorted(PricingTerms t) =>
            t.EffectivePeakWindows.OrderBy(w => w.Start).ThenBy(w => w.End).ThenBy(w => w.Days).ThenBy(w => w.Multiplier);

        return WithoutPeak(this) == WithoutPeak(other) && Sorted(this).SequenceEqual(Sorted(other));
    }

    /// <summary>
    /// Whether both tariffs have the same legacy peak fields (two windows and the weekdays-only flag), whatever their
    /// weekly schedules.
    /// </summary>
    /// <param name="other">Tariff to compare with.</param>
    /// <returns>True when the legacy peak fields are equal.</returns>
    public bool HasSameLegacyPeakAs(PricingTerms other) =>
        PeakStart == other.PeakStart && PeakEnd == other.PeakEnd && SecondPeakStart == other.SecondPeakStart
        && SecondPeakEnd == other.SecondPeakEnd && PeakWeekdaysOnly == other.PeakWeekdaysOnly;

    /// <summary>
    /// Whether the legacy peak fields say everything about the schedule: at most two windows with the shared
    /// multiplier, both on weekdays or both every day. Only then can a client that only knows those fields edit it
    /// without losing anything.
    /// </summary>
    /// <returns>True for a legacy tariff or a schedule equal to its legacy summary.</returns>
    public bool LegacyFieldsDescribeSchedule()
    {
        if (PeakWindows is null)
        {
            return true;
        }

        /// <summary>Windows in a fixed order, so the order they were entered does not matter.</summary>
        /// <param name="windows">Windows to sort.</param>
        /// <returns>Windows sorted by start, end and days.</returns>
        static IEnumerable<PeakWindow> Sorted(IEnumerable<PeakWindow> windows) =>
            windows.OrderBy(w => w.Start).ThenBy(w => w.End).ThenBy(w => w.Days);

        return PeakWindows.Count > 0 && Sorted(PeakWindows).SequenceEqual(Sorted(LegacyWindows()));
    }

    /// <summary>
    /// Schedule equivalent of the legacy fields: the first window, the second one when set, both on weekdays or every
    /// day.
    /// </summary>
    /// <returns>One or two windows.</returns>
    private List<PeakWindow> LegacyWindows()
    {
        var days = PeakWeekdaysOnly ? PeakDays.Weekdays : PeakDays.All;
        var windows = new List<PeakWindow> { new(PeakStart, PeakEnd, days) };
        if (SecondPeakStart is { } start && SecondPeakEnd is { } end)
        {
            windows.Add(new PeakWindow(start, end, days));
        }

        return windows;
    }
}
