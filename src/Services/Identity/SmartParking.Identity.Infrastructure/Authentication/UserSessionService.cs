using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Shared.Contracts.Auth;
using SmartParking.Shared.Infrastructure.Authentication;
using StackExchange.Redis;

namespace SmartParking.Identity.Infrastructure.Authentication;

public class UserSessionService : IUserSessionService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<UserSessionService> _logger;
    private readonly bool _allowWhenRedisUnavailable;
    private readonly ConcurrentDictionary<Guid, UserSessionModel> _devSessions = new();
    private readonly ConcurrentDictionary<string, Guid> _devRefreshTokens = new();
    private readonly ConcurrentDictionary<(Guid UserId, Guid SessionId), Task<bool>> _inFlightValidations = new();

    public UserSessionService(
        IConnectionMultiplexer redis,
        ILogger<UserSessionService> logger,
        IOptions<SessionValidationOptions>? options = null)
    {
        _redis = redis;
        _logger = logger;
        _allowWhenRedisUnavailable = options?.Value.AllowWhenRedisUnavailable ?? false;
    }

    public async Task<Guid> CreateSessionAsync(
        Guid userId,
        string? ipAddress,
        string? deviceInfo,
        string refreshToken,
        TimeSpan sessionExpiry,
        TimeSpan refreshTokenExpiry,
        CancellationToken cancellationToken = default)
    {
        var sessionId = Guid.NewGuid();
        var session = new UserSessionModel
        {
            SessionId = sessionId,
            IpAddress = ipAddress,
            DeviceInfo = deviceInfo,
            LoggedInAt = DateTime.UtcNow,
            RefreshToken = refreshToken,
            RefreshTokenExpiryTime = DateTime.UtcNow.Add(refreshTokenExpiry)
        };

        if (!_redis.IsConnected)
        {
            if (_allowWhenRedisUnavailable)
            {
                if (_devSessions.TryGetValue(userId, out var oldSession) && !string.IsNullOrWhiteSpace(oldSession.RefreshToken))
                {
                    _devRefreshTokens.TryRemove(oldSession.RefreshToken, out _);
                }

                _devSessions[userId] = session;
                _devRefreshTokens[refreshToken] = userId;
                return sessionId;
            }

            _logger.LogError("Redis is not connected. Cannot create session for user {UserId}.", userId);
            throw new ServiceUnavailableException(ErrorCodes.ServiceUnavailable, AuthMessages.SessionRevokeFailed);
        }

        try
        {
            var db = _redis.GetDatabase();

            // Revoke any previous refresh token mapping for this user
            var existingSession = await GetCurrentSessionAsync(userId);
            if (existingSession != null && !string.IsNullOrWhiteSpace(existingSession.RefreshToken))
            {
                await db.KeyDeleteAsync(SessionCacheContract.ForRefreshToken(existingSession.RefreshToken));
            }

            var sessionJson = JsonSerializer.Serialize(session);

            var setSessionTask = db.StringSetAsync(SessionCacheContract.ForUser(userId), sessionJson, refreshTokenExpiry);
            var setRefreshTokenTask = db.StringSetAsync(SessionCacheContract.ForRefreshToken(refreshToken), userId.ToString(), refreshTokenExpiry);

            await Task.WhenAll(setSessionTask, setRefreshTokenTask);

            _logger.LogInformation("Single active session {SessionId} created in Redis for user {UserId}.",
                sessionId, userId);
            return sessionId;
        }
        catch (Exception ex) when (ex is not ServiceUnavailableException)
        {
            _logger.LogError(ex, "Failed to create Redis session {SessionId} for user {UserId}.", sessionId, userId);
            throw new ServiceUnavailableException(ErrorCodes.ServiceUnavailable, AuthMessages.SessionRevokeFailed, null, ex);
        }
    }

    /// <summary>
    /// Validates whether the specified session is active for the user, coalescing concurrent lookups
    /// and extracting <c>SessionId</c> directly from Redis UTF-8 bytes without full deserialization.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="sessionId">Expected active session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if the session is active and matches <paramref name="sessionId"/>; otherwise <c>false</c>.</returns>
    public async Task<bool> ValidateSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (!_redis.IsConnected)
        {
            return _allowWhenRedisUnavailable &&
                   _devSessions.TryGetValue(userId, out var s) &&
                   s.SessionId == sessionId &&
                   s.RefreshTokenExpiryTime >= DateTime.UtcNow;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var key = (userId, sessionId);
        var sharedTask = _inFlightValidations.GetOrAdd(key, static (k, svc) => svc.ValidateSessionInternalAsync(k.UserId, k.SessionId), this);
        try
        {
            return await sharedTask.WaitAsync(cancellationToken);
        }
        finally
        {
            _inFlightValidations.TryRemove(new KeyValuePair<(Guid, Guid), Task<bool>>(key, sharedTask));
        }
    }

    /// <summary>
    /// Reads the cached session payload from Redis and verifies <c>SessionId</c>.
    /// </summary>
    /// <param name="userId">User identifier.</param>
    /// <param name="sessionId">Expected active session identifier.</param>
    /// <returns><c>true</c> when Redis holds a matching session; otherwise <c>false</c>.</returns>
    private async Task<bool> ValidateSessionInternalAsync(Guid userId, Guid sessionId)
    {
        try
        {
            var db = _redis.GetDatabase();
            var value = await db.StringGetAsync(SessionCacheContract.ForUser(userId));

            if (!value.IsNullOrEmpty)
            {
                return RedisSessionValidator.TryReadSessionId((byte[]?)value, out var currentSessionId)
                       && currentSessionId == sessionId;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis error during session validation for user {UserId}.", userId);
        }

        return false;
    }

    /// <summary>
    /// Retrieves the active session model for the specified user from the in-memory store or Redis.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <returns>The active session model if found; otherwise, null.</returns>
    private async Task<UserSessionModel?> GetCurrentSessionAsync(Guid userId)
    {
        if (!_redis.IsConnected)
        {
            return _allowWhenRedisUnavailable && _devSessions.TryGetValue(userId, out var s) && s.RefreshTokenExpiryTime >= DateTime.UtcNow
                ? s
                : null;
        }

        try
        {
            var db = _redis.GetDatabase();
            var value = await db.StringGetAsync(SessionCacheContract.ForUser(userId));

            if (!value.IsNullOrEmpty)
            {
                return JsonSerializer.Deserialize<UserSessionModel>(value.ToString());
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis error getting session for user {UserId}.", userId);
        }

        return null;
    }

    public async Task<Guid?> GetUserIdByRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (!_redis.IsConnected)
        {
            return _allowWhenRedisUnavailable &&
                   _devRefreshTokens.TryGetValue(refreshToken, out var uid) &&
                   _devSessions.TryGetValue(uid, out var s) &&
                   s.RefreshToken == refreshToken &&
                   s.RefreshTokenExpiryTime >= DateTime.UtcNow
                ? uid
                : null;
        }

        try
        {
            var db = _redis.GetDatabase();
            var userIdStr = await db.StringGetAsync(SessionCacheContract.ForRefreshToken(refreshToken));

            if (!userIdStr.IsNullOrEmpty && Guid.TryParse(userIdStr.ToString(), out var userId))
            {
                var session = await GetCurrentSessionAsync(userId);
                if (session != null && session.RefreshToken == refreshToken && session.RefreshTokenExpiryTime >= DateTime.UtcNow)
                {
                    return userId;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis error getting userId by refresh token.");
        }

        return null;
    }

    /// <summary>
    /// Revokes the user's active session and refresh token in Redis.
    /// </summary>
    /// <param name="userId">The user whose session is revoked.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="ServiceUnavailableException">Redis is connected but the revoke command failed.</exception>
    public async Task RevokeSessionAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (_devSessions.TryRemove(userId, out var devSession) && !string.IsNullOrWhiteSpace(devSession.RefreshToken))
        {
            _devRefreshTokens.TryRemove(devSession.RefreshToken, out _);
        }

        if (!_redis.IsConnected)
        {
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            var existingSession = await GetCurrentSessionAsync(userId);

            if (existingSession != null && !string.IsNullOrWhiteSpace(existingSession.RefreshToken))
            {
                await db.KeyDeleteAsync(SessionCacheContract.ForRefreshToken(existingSession.RefreshToken));
            }

            await db.KeyDeleteAsync(SessionCacheContract.ForUser(userId));
            _logger.LogInformation("Active session and refresh token for user {UserId} revoked from Redis.", userId);
        }
        catch (Exception ex)
        {
            // Other services trust the Redis session, so a silent failure would leave a revoked user signed in
            _logger.LogError(ex, "Error while revoking session for user {UserId} from Redis.", userId);
            throw new ServiceUnavailableException(ErrorCodes.ServiceUnavailable, AuthMessages.SessionRevokeFailed, null, ex);
        }
    }
}
