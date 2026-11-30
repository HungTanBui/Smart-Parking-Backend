using System.Security.Claims;

namespace SmartParking.ApiGateway;

/// <summary>
/// Creates partition keys used by the API gateway rate limiting policies.
/// </summary>
public static class RateLimitPartitionKeys
{
    /// <summary>
    /// Creates the partition key for the general rate limiting policy.
    /// </summary>
    /// <param name="context">The current HTTP request context.</param>
    /// <returns>A user key for authenticated users or an IP key for guests.</returns>
    public static string ForGeneralPolicy(HttpContext context)
    {
        var userId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? context.User.FindFirst("sub")?.Value;
        return userId is not null
            ? $"user:{userId}"
            : $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
    }
}
