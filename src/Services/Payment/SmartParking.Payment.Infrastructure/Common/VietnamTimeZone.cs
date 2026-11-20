namespace SmartParking.Payment.Infrastructure.Common;

/// <summary>
/// Converts UTC timestamps to Vietnam local time (UTC+7) consistently across Windows and Linux Docker hosts.
/// </summary>
internal static class VietnamTimeZone
{
    private static readonly TimeZoneInfo Instance = ResolveTimeZone();

    /// <summary>
    /// Converts a <see cref="DateTime"/> to Vietnam local time (Asia/Ho_Chi_Minh, UTC+7).
    /// </summary>
    /// <param name="utcOrUnspecified">Timestamp in UTC or Unspecified (treated as UTC).</param>
    /// <returns>Corresponding local <see cref="DateTime"/> in UTC+7.</returns>
    public static DateTime ToVietnamTime(DateTime utcOrUnspecified)
    {
        var utc = utcOrUnspecified.Kind == DateTimeKind.Utc
            ? utcOrUnspecified
            : DateTime.SpecifyKind(utcOrUnspecified, DateTimeKind.Utc);

        return TimeZoneInfo.ConvertTimeFromUtc(utc, Instance);
    }

    private static TimeZoneInfo ResolveTimeZone()
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone(
            "Asia/Ho_Chi_Minh",
            TimeSpan.FromHours(7),
            "Indochina Time",
            "Indochina Standard Time");
    }
}
