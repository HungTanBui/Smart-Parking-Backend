using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Domain.ValueObjects;

/// <summary>
/// One peak-hour window of a lot's weekly schedule, in Vietnam wall-clock time.
/// A window whose end is before its start crosses midnight and belongs to the day it starts.
/// </summary>
/// <param name="Start">Local start (inclusive).</param>
/// <param name="End">Local end (exclusive).</param>
/// <param name="Days">Days the window starts on.</param>
/// <param name="Multiplier">Window-specific multiplier; null uses the tariff's shared peak multiplier.</param>
public sealed record PeakWindow(TimeOnly Start, TimeOnly End, PeakDays Days, decimal? Multiplier = null)
{
    /// <summary>Upper bound of windows per tariff, keeps the form and the evaluation small.</summary>
    public const int MaxWindows = 10;

    /// <summary>
    /// Flag of a calendar day.
    /// </summary>
    /// <param name="day">Day of the week.</param>
    /// <returns>The matching <see cref="PeakDays"/> flag.</returns>
    public static PeakDays DayFlag(DayOfWeek day) =>
        day == DayOfWeek.Sunday ? PeakDays.Sunday : (PeakDays)(1 << ((int)day - 1));

    /// <summary>
    /// Builds the flags from ISO day numbers (1 = Monday … 7 = Sunday), as used by the API.
    /// </summary>
    /// <param name="isoDays">ISO day numbers; values outside 1–7 are ignored.</param>
    /// <returns>The combined flags.</returns>
    public static PeakDays FromIsoDays(IEnumerable<int> isoDays) =>
        isoDays.Where(d => d is >= 1 and <= 7).Aggregate(PeakDays.None, (acc, d) => acc | (PeakDays)(1 << (d - 1)));

    /// <summary>
    /// ISO day numbers (1 = Monday … 7 = Sunday) of the flags, in order.
    /// </summary>
    /// <param name="days">Day flags.</param>
    /// <returns>Sorted ISO day numbers.</returns>
    public static IReadOnlyList<int> ToIsoDays(PeakDays days) =>
        Enumerable.Range(1, 7).Where(d => days.HasFlag((PeakDays)(1 << (d - 1)))).ToList();

    private const int MinutesPerDay = 1440;
    private const int MinutesPerWeek = 7 * MinutesPerDay;

    /// <summary>
    /// First pair of windows that share some time on the same day (a window crossing midnight also covers the
    /// early morning of the next day). Windows that only touch (17:00–19:00 and 19:00–23:00) do not overlap.
    /// </summary>
    /// <param name="windows">The schedule.</param>
    /// <returns>The overlap, or null when no two windows overlap.</returns>
    public static PeakWindowOverlap? FindOverlap(IReadOnlyList<PeakWindow> windows)
    {
        var intervals = windows.Select(WeekIntervals).ToList();
        for (var i = 0; i < intervals.Count; i++)
        {
            for (var j = i + 1; j < intervals.Count; j++)
            {
                foreach (var (aStart, aEnd) in intervals[i])
                {
                    foreach (var (bStart, bEnd) in intervals[j])
                    {
                        var from = Math.Max(aStart, bStart);
                        var to = Math.Min(aEnd, bEnd);
                        if (from < to)
                        {
                            return new PeakWindowOverlap(
                                i, j, from / MinutesPerDay + 1,
                                TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(from % MinutesPerDay)),
                                TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(to % MinutesPerDay)));
                        }
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Minutes of the week covered by a window, from Monday 00:00; a window crossing midnight on Sunday wraps to
    /// Monday morning.
    /// </summary>
    /// <param name="window">Peak window.</param>
    /// <returns>Half-open intervals [start, end) in minutes of the week.</returns>
    private static List<(int Start, int End)> WeekIntervals(PeakWindow window)
    {
        var result = new List<(int, int)>();
        if (window.Start == window.End)
        {
            return result;
        }

        var start = (int)window.Start.ToTimeSpan().TotalMinutes;
        var end = (int)window.End.ToTimeSpan().TotalMinutes;
        var length = end > start ? end - start : MinutesPerDay - start + end;
        foreach (var day in ToIsoDays(window.Days))
        {
            var from = (day - 1) * MinutesPerDay + start;
            var to = from + length;
            if (to <= MinutesPerWeek)
            {
                result.Add((from, to));
            }
            else
            {
                result.Add((from, MinutesPerWeek));
                result.Add((0, to - MinutesPerWeek));
            }
        }

        return result;
    }
}

/// <summary>Two windows of a schedule that share time.</summary>
/// <param name="First">Index of the first window.</param>
/// <param name="Second">Index of the second window.</param>
/// <param name="IsoDay">Day the shared time falls on: 1 = Monday … 7 = Sunday.</param>
/// <param name="From">Start of the shared time.</param>
/// <param name="To">End of the shared time.</param>
public sealed record PeakWindowOverlap(int First, int Second, int IsoDay, TimeOnly From, TimeOnly To);
