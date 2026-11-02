using System.Threading.RateLimiting;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Shared.Contracts.Responses;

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
            options.AddPolicy(Policy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = PermitPerMinute, Window = TimeSpan.FromMinutes(1) }));

            options.OnRejected = (context, cancellationToken) =>
            {
                // The team uses only 400/401/403/404/500 for errors: a rate limit is a 400 told apart by errorCode
                context.HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
                return new ValueTask(context.HttpContext.Response.WriteAsJsonAsync(
                    ApiErrorResponse.Fail(AuthMessages.TooManyRequests, ErrorCodes.TooManyRequests), cancellationToken));
            };
        });
}
