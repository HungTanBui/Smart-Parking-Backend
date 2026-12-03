namespace SmartParking.Booking.Application.Common.Time;

/// <summary>
/// The one rule Booking uses to read a reservation time as UTC. Quote and create both go through it so they always
/// price the same interval.
/// </summary>
public static class ReservationTime
{
    /// <summary>
    /// Returns the same instant with kind UTC. A time without kind is taken as UTC (clients send ISO-8601 with Z);
    /// a local time (JSON with an offset) is converted, so a UTC+7 host does not shift it by seven hours.
    /// </summary>
    /// <param name="value">Time from the request.</param>
    /// <returns>The time as UTC.</returns>
    public static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
