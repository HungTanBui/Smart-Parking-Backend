namespace SmartParking.Workforce.Tests.Infrastructure;

/// <summary>
/// Clock for API tests: real time until a test calls <see cref="Set"/>. Tests that set it must call
/// <see cref="Reset"/> when done (the factory is shared by the whole collection).
/// </summary>
public sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset? _now;

    public override DateTimeOffset GetUtcNow() => _now ?? DateTimeOffset.UtcNow;

    public void Set(DateTimeOffset now) => _now = now.ToUniversalTime();

    public void Advance(TimeSpan by) => _now = GetUtcNow() + by;

    public void Reset() => _now = null;
}
