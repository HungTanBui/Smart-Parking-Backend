using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using SmartParking.Shared.Contracts.Responses;

namespace SmartParking.Payment.API.RateLimiting;

/// <summary>
/// Per-user rate limit for wallet recipient lookups, which reveal whether a phone number or user id exists.
/// </summary>
public static class RecipientLookupRateLimit
{
    /// <summary>
    /// Policy name used with <c>[EnableRateLimiting]</c>.
    /// </summary>
    public const string PolicyName = "wallet-recipient-lookup";

    /// <summary>
    /// Error code returned with HTTP 429.
    /// </summary>
    public const string ErrorCode = "TOO_MANY_REQUESTS";

    /// <summary>
    /// Message returned with HTTP 429.
    /// </summary>
    public const string Message = "Bạn tra cứu người nhận quá nhiều lần. Vui lòng thử lại sau 1 phút.";

    /// <summary>
    /// Registers the fixed-window policy (default 20 requests per minute per user).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Application configuration (<c>Payment:RecipientLookupPermitPerMinute</c>).</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRecipientLookupRateLimit(this IServiceCollection services, IConfiguration configuration)
    {
        var permitLimit = configuration.GetValue("Payment:RecipientLookupPermitPerMinute", 20);
        if (permitLimit <= 0)
        {
            permitLimit = 20;
        }

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                await context.HttpContext.Response.WriteAsJsonAsync(
                    ApiResponse<object>.Fail(Message, ErrorCode),
                    cancellationToken);
            };

            options.AddPolicy(PolicyName, httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    PartitionKey(httpContext),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permitLimit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    }));
        });

        return services;
    }

    private static string PartitionKey(HttpContext httpContext)
    {
        var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                     ?? httpContext.User.FindFirstValue("sub");
        if (!string.IsNullOrWhiteSpace(userId))
        {
            return "user:" + userId;
        }

        // The endpoints require auth, so this only covers requests rejected later; keep them in one IP bucket.
        return "ip:" + (httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
    }
}
