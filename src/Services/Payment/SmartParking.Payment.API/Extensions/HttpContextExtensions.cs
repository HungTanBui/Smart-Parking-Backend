namespace SmartParking.Payment.API.Extensions;

/// <summary>
/// HTTP context extension helpers for Payment API.
/// </summary>
public static class HttpContextExtensions
{
    /// <summary>
    /// Resolves the client IP address from X-Forwarded-For or RemoteIpAddress.
    /// </summary>
    public static string GetClientIpAddress(this HttpContext httpContext)
    {
        if (httpContext.Request.Headers.TryGetValue("X-Forwarded-For", out var forwardedFor) && !string.IsNullOrWhiteSpace(forwardedFor))
        {
            return forwardedFor.ToString().Split(',')[0].Trim();
        }

        return httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
    }
}

