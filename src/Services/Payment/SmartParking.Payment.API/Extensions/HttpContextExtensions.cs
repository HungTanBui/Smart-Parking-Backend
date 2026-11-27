namespace SmartParking.Payment.API.Extensions;

/// <summary>
/// HTTP context extension helpers for Payment API.
/// </summary>
public static class HttpContextExtensions
{
    /// <summary>
    /// Resolves the client IP address (already resolved from trusted forwarded headers).
    /// </summary>
    public static string GetClientIpAddress(this HttpContext httpContext)
    {
        // UseForwardedHeaders has already applied X-Forwarded-For when the hop is a trusted proxy;
        // reading the header here would let any caller choose the IP stored in sessions and audit rows.

        return httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
    }
}

