using System.Globalization;

namespace SmartParking.Shared.Pricing;

/// <summary>
/// One peak window of a weekly schedule, Vietnam wall-clock time (UTC+7, no DST). A window whose end is before its
/// start crosses midnight and belongs to the day it starts.
/// </summary>
public sealed record PeakWindowSpec
{
    /// <summary>
    /// Creates a window.
    /// </summary>
    /// <param name="start">Local start (inclusive).</param>
    /// <param name="end">Local end (exclusive); before <paramref name="start"/> = crosses midnight.</param>
    /// <param name="days">Days the window starts on; duplicates are collapsed.</param>
    /// <param name="multiplier">Window multiplier as received (already capped by Parking).</param>
    public PeakWindowSpec(TimeOnly start, TimeOnly end, IEnumerable<DayOfWeek> days, decimal multiplier)
    {
        ArgumentNullException.ThrowIfNull(days);
        Start = start;
        End = end;
        var set = new HashSet<DayOfWeek>(days.Where(d => d is >= DayOfWeek.Sunday and <= DayOfWeek.Saturday));
        Days = set;
        IsoDays = set.Select(ToIsoDay).OrderBy(d => d).ToList();
        Multiplier = multiplier;
    }

    /// <summary>Local start (inclusive).</summary>
    public TimeOnly Start { get; }

    /// <summary>Local end (exclusive); <see cref="End"/> &lt; <see cref="Start"/> crosses midnight.</summary>
    public TimeOnly End { get; }

    /// <summary>Days the window STARTS on.</summary>
    public IReadOnlySet<DayOfWeek> Days { get; }

    /// <summary>Window multiplier as received (already capped by Parking).</summary>
    public decimal Multiplier { get; }

    /// <summary>Whether the window crosses midnight.</summary>
    public bool CrossesMidnight => End < Start;

    /// <summary>Whether the window can never match (start = end or no day).</summary>
    public bool IsEmpty => Start == End || Days.Count == 0;

    /// <summary>ISO days of <see cref="Days"/> (1 = Monday … 7 = Sunday), sorted.</summary>
    public IReadOnlyList<int> IsoDays { get; }

    /// <summary>
    /// Parses the gRPC/JSON form of a window. Invalid ISO days are ignored and duplicates collapsed.
    /// </summary>
    /// <param name="start">Start, "HH:mm".</param>
    /// <param name="end">End, "HH:mm".</param>
    /// <param name="isoDays">ISO days (1 = Monday … 7 = Sunday).</param>
    /// <param name="multiplier">Multiplier.</param>
    /// <param name="spec">The window, or null when the input is not usable.</param>
    /// <returns>False when a time is not "HH:mm", no ISO day is valid, or the multiplier is NaN/Infinity.</returns>
    public static bool TryParse(string? start, string? end, IEnumerable<int> isoDays, double multiplier, out PeakWindowSpec? spec)
    {
        spec = null;
        // decimal cannot hold NaN, infinities or huge values; such a multiplier is a broken message, not a price
        if (double.IsNaN(multiplier) || double.IsInfinity(multiplier) || Math.Abs(multiplier) > 1_000_000d)
        {
            return false;
        }

        return TryCreate(start, end, isoDays, (decimal)multiplier, out spec);
    }

    /// <summary>
    /// Parses a whole schedule received from Parking, keeping the order. An unusable window is skipped (it would not
    /// raise the price) and at most <see cref="PeakWindowJson.MaxWindows"/> usable windows are kept (SEC-SEG-05).
    /// </summary>
    /// <param name="raw">Windows in their gRPC form, or null when the sender has none.</param>
    /// <param name="onSkip">Called with the reason each time an unusable window is skipped, and once when the rest
    /// of the schedule is dropped for going over the limit.</param>
    /// <returns>The usable windows (possibly empty).</returns>
    public static IReadOnlyList<PeakWindowSpec> ParseAll(
        IEnumerable<(string Start, string End, IEnumerable<int> IsoDays, double Multiplier)>? raw,
        Action<string>? onSkip = null)
    {
        var result = new List<PeakWindowSpec>();
        foreach (var (start, end, isoDays, multiplier) in raw ?? [])
        {
            if (result.Count == PeakWindowJson.MaxWindows)
            {
                onSkip?.Invoke($"more than {PeakWindowJson.MaxWindows} windows, the rest are dropped");
                break;
            }

            if (TryParse(start, end, isoDays, multiplier, out var spec))
            {
                result.Add(spec!);
            }
            else
            {
                onSkip?.Invoke("unreadable window");
            }
        }

        return result;
    }

    /// <summary>
    /// Builds a window from its text form with a decimal multiplier (shared by the gRPC and JSON readers).
    /// </summary>
    /// <param name="start">Start, "HH:mm".</param>
    /// <param name="end">End, "HH:mm".</param>
    /// <param name="isoDays">ISO days (1 = Monday … 7 = Sunday).</param>
    /// <param name="multiplier">Multiplier.</param>
    /// <param name="spec">The window, or null when the input is not usable.</param>
    /// <returns>False when a time is not "HH:mm" or no ISO day is valid.</returns>
    internal static bool TryCreate(string? start, string? end, IEnumerable<int>? isoDays, decimal multiplier, out PeakWindowSpec? spec)
    {
        spec = null;
        if (!TryParseTime(start, out var startTime) || !TryParseTime(end, out var endTime) || isoDays is null)
        {
            return false;
        }

        var days = isoDays.Where(d => d is >= 1 and <= 7).Select(FromIsoDay).ToList();
        if (days.Count == 0)
        {
            return false;
        }

        spec = new PeakWindowSpec(startTime, endTime, days, multiplier);
        return true;
    }

    /// <summary>
    /// Converts a day of the week to its ISO number.
    /// </summary>
    /// <param name="day">Day of the week.</param>
    /// <returns>1 = Monday … 7 = Sunday.</returns>
    internal static int ToIsoDay(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;

    /// <summary>
    /// Converts an ISO day number to a day of the week.
    /// </summary>
    /// <param name="isoDay">1 = Monday … 7 = Sunday.</param>
    /// <returns>The day of the week.</returns>
    private static DayOfWeek FromIsoDay(int isoDay) => isoDay == 7 ? DayOfWeek.Sunday : (DayOfWeek)isoDay;

    /// <summary>
    /// Parses an exact "HH:mm" time with the invariant culture.
    /// </summary>
    /// <param name="text">Text to parse.</param>
    /// <param name="time">The parsed time.</param>
    /// <returns>True when the text is a valid "HH:mm".</returns>
    private static bool TryParseTime(string? text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
