using System.Globalization;
using SmartParking.Shared.Pricing;

namespace SmartParking.Session.Application.DTOs;

/// <summary>
/// One peak surcharge line (same JSON shape as Booking's).
/// </summary>
/// <param name="Kind"><c>Peak</c> or <c>Occupancy</c> (nearly full, whole stay).</param>
/// <param name="Label">Vietnamese label, e.g. "Giờ cao điểm 17:00–19:00 (T2 23/11)" or "Bãi gần đầy".</param>
/// <param name="Start">Start of the first minute attributed to the line (UTC).</param>
/// <param name="End">End of the last minute attributed to the line (UTC).</param>
/// <param name="ScheduleStart">Configured window start "HH:mm"; null for <c>Occupancy</c>.</param>
/// <param name="ScheduleEnd">Configured window end "HH:mm"; null for <c>Occupancy</c>.</param>
/// <param name="Minutes">Minutes attributed to the line.</param>
/// <param name="Multiplier">Multiplier of the window or of the nearly-full state, e.g. 1.2.</param>
/// <param name="Amount">Surcharge of the line, VND; the lines add up to the peak surcharge.</param>
public sealed record PeakLineDto(
    string Kind,
    string Label,
    DateTime Start,
    DateTime End,
    string? ScheduleStart,
    string? ScheduleEnd,
    int Minutes,
    decimal Multiplier,
    long Amount)
{
    /// <summary>
    /// Maps a calculator line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The DTO.</returns>
    public static PeakLineDto From(PeakLine line) => new(
        line.Kind.ToString(),
        PeakLineLabels.Vietnamese(line),
        line.WindowStartUtc,
        line.WindowEndUtc,
        line.ScheduleStart?.ToString("HH:mm", CultureInfo.InvariantCulture),
        line.ScheduleEnd?.ToString("HH:mm", CultureInfo.InvariantCulture),
        line.Minutes,
        line.Multiplier,
        line.Amount);

    /// <summary>
    /// Maps calculator lines; null (old whole-stay rule) gives an empty list.
    /// </summary>
    /// <param name="lines">Lines, or null.</param>
    /// <returns>The DTOs.</returns>
    public static IReadOnlyList<PeakLineDto> FromAll(IReadOnlyList<PeakLine>? lines) =>
        lines is null ? [] : lines.Select(From).ToList();
}

/// <summary>
/// One billing block of the base fee (same JSON shape as Booking's).
/// </summary>
/// <param name="Kind"><c>FirstBlock</c>, <c>Hourly</c> or <c>Extended</c>.</param>
/// <param name="Start">Block start (UTC).</param>
/// <param name="End">Block end (UTC); may be after the real exit because of rounding.</param>
/// <param name="Minutes">Block length.</param>
/// <param name="Price">Block price, VND.</param>
public sealed record FeeBlockDto(string Kind, DateTime Start, DateTime End, int Minutes, long Price)
{
    /// <summary>
    /// Maps calculator blocks; null (old whole-stay rule or grace) gives an empty list.
    /// </summary>
    /// <param name="blocks">Blocks, or null.</param>
    /// <returns>The DTOs.</returns>
    public static IReadOnlyList<FeeBlockDto> FromAll(IReadOnlyList<FeeBlock>? blocks) =>
        blocks is null ? [] : blocks.Select(b => new FeeBlockDto(b.Kind.ToString(), b.StartUtc, b.EndUtc, b.Minutes, b.Price)).ToList();
}
