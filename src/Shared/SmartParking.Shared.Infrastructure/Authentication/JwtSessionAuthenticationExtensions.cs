using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SmartParking.Shared.Contracts.Responses;
using StackExchange.Redis;

namespace SmartParking.Shared.Infrastructure.Authentication;

/// <summary>
/// Registers JWT bearer authentication for services that share the Identity signing key
/// (same JwtSettings) and checks that the token's session is still the user's current
/// session in Redis (single active session per user), exactly like Identity does.
/// </summary>
public static class JwtSessionAuthenticationExtensions
{
    public const string SessionTerminatedCode = "SESSION_TERMINATED";
    public const string SessionUnavailableCode = "SESSION_VALIDATION_UNAVAILABLE";

    // Same message as Identity so the frontend handles both services the same way
    private const string SessionTerminatedMessage =
        "Tài khoản của bạn đã được đăng nhập từ một thiết bị hoặc vị trí khác. Phiên làm việc này đã kết thúc.";
    private const string SessionUnavailableMessage =
        "Không kiểm tra được phiên đăng nhập. Vui lòng thử lại sau.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static IServiceCollection AddSessionValidatedJwtBearer(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtSection = configuration.GetSection("JwtSettings");
        var secret = jwtSection["Secret"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new InvalidOperationException("JwtSettings:Secret is not configured (JWT_SECRET in .env).");
        }

        services.Configure<SessionValidationOptions>(configuration.GetSection(SessionValidationOptions.SectionName));

        // Same Redis connection settings as Identity (db 0, no abort on connect failure)
        services.TryAddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(configuration.GetConnectionString("Redis") ?? "localhost:6379");
            options.AbortOnConnectFail = false;
            options.ConnectRetry = 1;
            options.ConnectTimeout = 1000;
            options.SyncTimeout = 1000;
            options.AsyncTimeout = 1000;
            return ConnectionMultiplexer.Connect(options);
        });
        services.TryAddSingleton<ISessionValidator, RedisSessionValidator>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtSection["Issuer"],
                    ValidAudience = jwtSection["Audience"],
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
                    ClockSkew = TimeSpan.Zero
                };

                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = ValidateSessionAsync,
                    OnChallenge = WriteChallengeErrorAsync,
                    OnForbidden = WriteForbiddenErrorAsync
                };
            });

        return services;
    }

    private static async Task ValidateSessionAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        var userIdClaim = principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value
                       ?? principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        var sessionIdClaim = principal?.FindFirst(JwtRegisteredClaimNames.Sid)?.Value
                          ?? principal?.FindFirst("sessionId")?.Value;

        if (!Guid.TryParse(userIdClaim, out var userId) || !Guid.TryParse(sessionIdClaim, out var sessionId))
        {
            context.Fail("INVALID_TOKEN_CLAIMS");
            return;
        }

        var services = context.HttpContext.RequestServices;
        var validator = services.GetRequiredService<ISessionValidator>();
        var result = await validator.ValidateAsync(userId, sessionId, context.HttpContext.RequestAborted);

        switch (result)
        {
            case SessionValidationResult.Valid:
                return;

            case SessionValidationResult.Terminated:
                context.Fail(SessionTerminatedCode);
                return;

            case SessionValidationResult.Unavailable:
                var options = services.GetRequiredService<IOptionsMonitor<SessionValidationOptions>>().CurrentValue;
                if (options.AllowWhenRedisUnavailable)
                {
                    services.GetRequiredService<ILoggerFactory>()
                        .CreateLogger(typeof(JwtSessionAuthenticationExtensions).FullName!)
                        .LogWarning(
                            "Session store unavailable: request for user {UserId} accepted WITHOUT session validation (SessionValidation:AllowWhenRedisUnavailable=true).",
                            userId);
                    return;
                }

                context.Fail(SessionUnavailableCode);
                return;
        }
    }

    private static async Task WriteChallengeErrorAsync(JwtBearerChallengeContext context)
    {
        context.HandleResponse();
        var failure = context.AuthenticateFailure?.Message;

        if (failure == SessionTerminatedCode)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            var payload = ApiErrorResponse.Fail(SessionTerminatedMessage, SessionTerminatedCode);
            await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
            return;
        }

        if (failure == SessionUnavailableCode)
        {
            // Allowed codes constraint: 500 Internal Server Error instead of 503
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json";
            var payload = ApiErrorResponse.Fail(SessionUnavailableMessage, SessionUnavailableCode);
            await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
            return;
        }

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.ContentType = "application/json";
        var defaultPayload = ApiErrorResponse.Fail("Chưa xác thực quyền truy cập.", "UNAUTHORIZED");
        await context.Response.WriteAsync(JsonSerializer.Serialize(defaultPayload, JsonOptions));
    }

    private static async Task WriteForbiddenErrorAsync(ForbiddenContext context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "application/json";
        var payload = ApiErrorResponse.Fail("Không có quyền truy cập tài nguyên này.", "FORBIDDEN");
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}
