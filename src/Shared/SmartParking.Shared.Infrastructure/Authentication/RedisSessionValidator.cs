using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace SmartParking.Shared.Infrastructure.Authentication;

/// <summary>
/// Reads the session Identity stores in Redis (<see cref="SessionKeys"/>).
/// Identity's in-memory fallback lives inside the Identity process and is not visible
/// here, so when Redis is down the result is <see cref="SessionValidationResult.Unavailable"/>.
/// </summary>
public class RedisSessionValidator : ISessionValidator
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<RedisSessionValidator> _logger;

    public RedisSessionValidator(IConnectionMultiplexer redis, ILogger<RedisSessionValidator> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    public async Task<SessionValidationResult> ValidateAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (!_redis.IsConnected)
        {
            return SessionValidationResult.Unavailable;
        }

        RedisValue value;
        try
        {
            value = await _redis.GetDatabase().StringGetAsync(SessionKeys.ForUser(userId));
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            _logger.LogWarning(ex, "Redis error while validating session for user {UserId}.", userId);
            return SessionValidationResult.Unavailable;
        }

        if (value.IsNullOrEmpty)
        {
            return SessionValidationResult.Terminated;
        }

        return TryReadSessionId(value.ToString(), out var currentSessionId) && currentSessionId == sessionId
            ? SessionValidationResult.Valid
            : SessionValidationResult.Terminated;
    }

    /// <summary>Reads "SessionId" from the session JSON written by Identity.</summary>
    public static bool TryReadSessionId(string sessionJson, out Guid sessionId)
    {
        sessionId = Guid.Empty;
        try
        {
            using var document = JsonDocument.Parse(sessionJson);
            return document.RootElement.TryGetProperty("SessionId", out var property)
                   && property.TryGetGuid(out sessionId);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
