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

    /// <summary>
    /// Resolves the Vietnam time zone using the default IANA and Windows identifiers.
    /// </summary>
    /// <returns>The resolved or fallback <see cref="TimeZoneInfo"/> for Vietnam (UTC+7).</returns>
    private static TimeZoneInfo ResolveTimeZone() =>
        ResolveTimeZone(["Asia/Ho_Chi_Minh", "SE Asia Standard Time"]);

    /// <summary>
    /// Resolves the first available system time zone from <paramref name="candidateIds"/>,
    /// falling back to a fixed UTC+7 custom time zone when none exist.
    /// </summary>
    /// <param name="candidateIds">Ordered candidate time zone identifiers.</param>
    /// <returns>Resolved or fallback <see cref="TimeZoneInfo"/> for Vietnam.</returns>
    internal static TimeZoneInfo ResolveTimeZone(IEnumerable<string> candidateIds)
    {
        foreach (var id in candidateIds)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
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
