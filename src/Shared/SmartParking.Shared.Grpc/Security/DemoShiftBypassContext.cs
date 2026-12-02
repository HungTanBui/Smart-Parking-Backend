namespace SmartParking.Shared.Grpc.Security;

/// <summary>
/// Propagates an HTTP request's opt-in staff demo shift-bypass flag across async calls and internal gRPC metadata.
/// Only honored by Parking when demo data is enabled for the host environment.
/// </summary>
public static class DemoShiftBypassContext
{
    /// <summary>HTTP request header sent by the web app while staff Demo mode is active.</summary>
    public const string HeaderName = "X-Demo-Shift-Bypass";

    /// <summary>Lowercase internal gRPC metadata key carrying the bypass flag between services.</summary>
    public const string GrpcMetadataKey = "x-demo-shift-bypass";

    private static readonly AsyncLocal<bool> CurrentBypass = new();

    /// <summary>Gets a value indicating whether Demo shift bypass is active in the current async execution flow.</summary>
    public static bool IsActive => CurrentBypass.Value;

    /// <summary>
    /// Sets whether Demo shift bypass is active for the returned scope and restores the previous flag on dispose.
    /// </summary>
    /// <param name="active">True when the incoming request carries the Demo shift-bypass header.</param>
    /// <returns>An <see cref="IDisposable"/> scope that restores the prior context state.</returns>
    public static IDisposable BeginScope(bool active)
    {
        var previous = CurrentBypass.Value;
        CurrentBypass.Value = active;
        return new BypassScope(previous);
    }

    private sealed class BypassScope(bool previous) : IDisposable
    {
        /// <summary>Restores the ambient Demo shift-bypass flag captured when the scope started.</summary>
        public void Dispose() => CurrentBypass.Value = previous;
    }
}
