using System.Threading.RateLimiting;
using SmartParking.Identity.Application.Common.Constants;

namespace SmartParking.Identity.API.Extensions;

public static class VneidRateLimit
{
    public const string Policy = "vneid";
    private const int PermitPerMinute = 10;

    /// <summary>
    /// Caps VNeID sign-in calls per client IP so mailed codes cannot be flooded or guessed in parallel.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <returns>The same service collection, for chaining.</returns>
    public static IServiceCollection AddVneidRateLimit(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            // RemoteIpAddress is the last X-Forwarded-For hop (set by UseForwardedHeaders from the gateway),
            // unlike GetClientIpAddress which trusts the first, client-written entry.
            // shortcut: the gateway also trusts any client X-Forwarded-For (KnownProxies cleared), so a spoofed header
            // still picks its own partition; the per-ticket send/guess caps in VneidLoginHandler are the real limit until the gateway trusts only known proxies.
            options.AddPolicy(Policy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = PermitPerMinute, Window = TimeSpan.FromMinutes(1) }));

            options.OnRejected = (context, cancellationToken) =>
            {
                // The team uses only 400/401/403/404/500 for errors: a rate limit is a 400 told apart by errorCode
                context.HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                return new ValueTask(context.HttpContext.Response.WriteAsJsonAsync(
                    new { success = false, message = AuthMessages.TooManyRequests, errorCode = ErrorCodes.TooManyRequests },
                    cancellationToken));
            };
        });
}
