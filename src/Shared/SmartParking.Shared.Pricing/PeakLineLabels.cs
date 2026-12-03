using System.Globalization;

namespace SmartParking.Shared.Pricing;

/// <summary>
/// Vietnamese labels of surcharge lines, shared by the Booking and Session DTOs.
/// </summary>
public static class PeakLineLabels
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    /// <summary>
    /// Label of a line. Peak: "Giờ cao điểm 17:00–19:00 (T2 23/11)" with the day and date the window occurrence STARTED
    /// (Vietnam time; a window crossing midnight started the day before its early-morning part); "Giờ cao điểm" when the
    /// line has no configured window times.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <returns>The label.</returns>
    public static string Vietnamese(PeakLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.ScheduleStart is not { } start || line.ScheduleEnd is not { } end)
        {
            return "Giờ cao điểm";
        }

        var local = DateTime.SpecifyKind(line.WindowStartUtc, DateTimeKind.Utc) + VietnamOffset;
        var day = start > end && TimeOnly.FromDateTime(local) < end ? local.Date.AddDays(-1) : local.Date;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Giờ cao điểm {start:HH:mm}–{end:HH:mm} ({DayName(day.DayOfWeek)} {day:dd/MM})");
    }

    /// <summary>
    /// Short Vietnamese day name.
    /// </summary>
    /// <param name="day">Day of the week.</param>
    /// <returns>T2 … T7 for Monday to Saturday, CN for Sunday.</returns>
    private static string DayName(DayOfWeek day) =>
        day == DayOfWeek.Sunday ? "CN" : "T" + ((int)day + 1).ToString(CultureInfo.InvariantCulture);
}
