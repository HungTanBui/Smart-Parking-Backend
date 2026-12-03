using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartParking.Shared.Contracts.Auth;
using StackExchange.Redis;

namespace SmartParking.Shared.Infrastructure.Authentication;

/// <summary>
/// Reads the session Identity stores in Redis (<see cref="SessionCacheContract"/>).
/// When Redis is down the result is <see cref="SessionValidationResult.Unavailable"/>.
/// </summary>
public class RedisSessionValidator : ISessionValidator
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<RedisSessionValidator> _logger;
    private readonly ConcurrentDictionary<(Guid UserId, Guid SessionId), Task<SessionValidationResult>> _inFlight = new();

    /// <summary>
    /// Initializes a new instance of <see cref="RedisSessionValidator"/>.
    /// </summary>
    /// <param name="redis">Redis connection multiplexer.</param>
    /// <param name="logger">Logger instance.</param>
    public RedisSessionValidator(IConnectionMultiplexer redis, ILogger<RedisSessionValidator> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    /// <summary>
    /// Validates whether the given session is still the user's active session in Redis,
    /// coalescing concurrent identical lookups in flight.
    /// </summary>
    /// <param name="userId">Authenticated user identifier.</param>
    /// <param name="sessionId">Session identifier from JWT claims.</param>
    /// <param name="cancellationToken">Cancellation token for the caller.</param>
    /// <returns>The current <see cref="SessionValidationResult"/>.</returns>
    public async Task<SessionValidationResult> ValidateAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (!_redis.IsConnected)
        {
            return SessionValidationResult.Unavailable;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var key = (userId, sessionId);
        var sharedTask = _inFlight.GetOrAdd(key, static (k, validator) => validator.ValidateInternalAsync(k.UserId, k.SessionId), this);
        try
        {
            return await sharedTask.WaitAsync(cancellationToken);
        }
        finally
        {
            _inFlight.TryRemove(new KeyValuePair<(Guid, Guid), Task<SessionValidationResult>>(key, sharedTask));
        }
    }

    /// <summary>
    /// Queries Redis for the user's session payload and compares the active session identifier.
    /// </summary>
    /// <param name="userId">Authenticated user identifier.</param>
    /// <param name="sessionId">Expected session identifier.</param>
    /// <returns>Validation status from Redis.</returns>
    private async Task<SessionValidationResult> ValidateInternalAsync(Guid userId, Guid sessionId)
    {
        RedisValue value;
        try
        {
            value = await _redis.GetDatabase().StringGetAsync(SessionCacheContract.ForUser(userId));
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

        return TryReadSessionId((byte[]?)value, out var currentSessionId) && currentSessionId == sessionId
            ? SessionValidationResult.Valid
            : SessionValidationResult.Terminated;
    }

    /// <summary>
    /// Reads <c>SessionId</c> directly from raw UTF-8 session JSON bytes without allocating a DOM.
    /// </summary>
    /// <param name="utf8Json">Raw UTF-8 JSON bytes stored in Redis.</param>
    /// <param name="sessionId">Extracted session identifier when found and valid.</param>
    /// <returns><c>true</c> if a valid <c>SessionId</c> GUID was extracted; otherwise <c>false</c>.</returns>
    public static bool TryReadSessionId(ReadOnlySpan<byte> utf8Json, out Guid sessionId)
    {
        sessionId = Guid.Empty;
        if (utf8Json.IsEmpty)
        {
            return false;
        }

        try
        {
            var reader = new Utf8JsonReader(utf8Json);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return false;
            }

            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName)
                {
                    if (reader.ValueTextEquals("SessionId"))
                    {
                        return reader.Read() && reader.TryGetGuid(out sessionId);
                    }

                    reader.Skip();
                }
            }

            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Reads <c>SessionId</c> from the session JSON string written by Identity.
    /// </summary>
    /// <param name="sessionJson">Session JSON string.</param>
    /// <param name="sessionId">Extracted session identifier when found and valid.</param>
    /// <returns><c>true</c> if a valid <c>SessionId</c> GUID was extracted; otherwise <c>false</c>.</returns>
    public static bool TryReadSessionId(string sessionJson, out Guid sessionId)
    {
        if (string.IsNullOrEmpty(sessionJson))
        {
            sessionId = Guid.Empty;
            return false;
        }

        return TryReadSessionId(Encoding.UTF8.GetBytes(sessionJson), out sessionId);
    }
}
