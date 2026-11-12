namespace SmartParking.Session.Tests;

/// <summary>
/// A clock frozen at a given instant, so fee assertions do not depend on when the suite runs
/// (the overnight surcharge starts at 22:00 Vietnam time).
/// </summary>
public sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
{
    /// <summary>10:00 Vietnam time (UTC+7): far from the overnight window.</summary>
    public static readonly DateTime DaytimeUtc = new(2026, 1, 15, 3, 0, 0, DateTimeKind.Utc);

    /// <summary>Clock at <see cref="DaytimeUtc"/>.</summary>
    public static FixedTimeProvider Daytime => new(DaytimeUtc);

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
}
