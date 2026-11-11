using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using StackExchange.Redis;

namespace SmartParking.Identity.Infrastructure.Authentication;

public class UserSessionService : IUserSessionService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<UserSessionService> _logger;
    private const string SessionPrefix = SmartParking.Shared.Infrastructure.Authentication.SessionKeys.UserSessionPrefix;
    private const string RefreshTokenPrefix = "refresh_token:";

    // Thread-safe in-memory fallbacks when Redis is offline
    private static readonly ConcurrentDictionary<Guid, UserSessionModel> _inMemorySessions = new();
    private static readonly ConcurrentDictionary<string, Guid> _inMemoryRefreshTokens = new();

    public UserSessionService(IConnectionMultiplexer redis, ILogger<UserSessionService> logger)
    {
        _redis = redis;
        _logger = logger;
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

        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();

                // Revoke any previous refresh token mapping for this user
                var existingSession = await GetCurrentSessionAsync(userId, cancellationToken);
                if (existingSession != null && !string.IsNullOrWhiteSpace(existingSession.RefreshToken))
                {
                    await db.KeyDeleteAsync($"{RefreshTokenPrefix}{existingSession.RefreshToken}");
                }

                var sessionJson = JsonSerializer.Serialize(session);

                var setSessionTask = db.StringSetAsync($"{SessionPrefix}{userId}", sessionJson, refreshTokenExpiry);
                var setRefreshTokenTask = db.StringSetAsync($"{RefreshTokenPrefix}{refreshToken}", userId.ToString(), refreshTokenExpiry);

                await Task.WhenAll(setSessionTask, setRefreshTokenTask);

                _logger.LogInformation("Single active session {SessionId} created in Redis for user {UserId}.",
                    sessionId, userId);
                return sessionId;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to create Redis session {SessionId} for user {UserId}. Falling back to in-memory store.", sessionId, userId);
            }
        }
        else
        {
            _logger.LogWarning("Redis is not connected. Creating session {SessionId} in memory for user {UserId}.", sessionId, userId);
        }

        // In-memory fallback
        if (_inMemorySessions.TryGetValue(userId, out var oldSession) && !string.IsNullOrWhiteSpace(oldSession.RefreshToken))
        {
            _inMemoryRefreshTokens.TryRemove(oldSession.RefreshToken, out _);
        }

        _inMemorySessions[userId] = session;
        _inMemoryRefreshTokens[refreshToken] = userId;

        return sessionId;
    }

    public async Task<bool> ValidateSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var value = await db.StringGetAsync($"{SessionPrefix}{userId}");

                if (!value.IsNullOrEmpty)
                {
                    var session = JsonSerializer.Deserialize<UserSessionModel>(value.ToString());
                    return session != null && session.SessionId == sessionId;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error during session validation for user {UserId}. Checking in-memory.", userId);
            }
        }

        // In-memory fallback
        if (_inMemorySessions.TryGetValue(userId, out var inMemSession))
        {
            return inMemSession.SessionId == sessionId && inMemSession.RefreshTokenExpiryTime >= DateTime.UtcNow;
        }

        return false;
    }

    public async Task<UserSessionModel?> GetCurrentSessionAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var value = await db.StringGetAsync($"{SessionPrefix}{userId}");

                if (!value.IsNullOrEmpty)
                {
                    return JsonSerializer.Deserialize<UserSessionModel>(value.ToString());
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error getting session for user {UserId}. Checking in-memory.", userId);
            }
        }

        // In-memory fallback
        if (_inMemorySessions.TryGetValue(userId, out var inMemSession))
        {
            if (inMemSession.RefreshTokenExpiryTime >= DateTime.UtcNow)
                return inMemSession;

            _inMemorySessions.TryRemove(userId, out _);
        }

        return null;
    }

    public async Task<Guid?> GetUserIdByRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var userIdStr = await db.StringGetAsync($"{RefreshTokenPrefix}{refreshToken}");

                if (!userIdStr.IsNullOrEmpty && Guid.TryParse(userIdStr.ToString(), out var userId))
                {
                    var session = await GetCurrentSessionAsync(userId, cancellationToken);
                    if (session != null && session.RefreshToken == refreshToken && session.RefreshTokenExpiryTime >= DateTime.UtcNow)
                    {
                        return userId;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error getting userId by refresh token. Checking in-memory.");
            }
        }

        // In-memory fallback
        if (_inMemoryRefreshTokens.TryGetValue(refreshToken, out var inMemUserId))
        {
            if (_inMemorySessions.TryGetValue(inMemUserId, out var inMemSession) &&
                inMemSession.RefreshToken == refreshToken &&
                inMemSession.RefreshTokenExpiryTime >= DateTime.UtcNow)
            {
                return inMemUserId;
            }

            _inMemoryRefreshTokens.TryRemove(refreshToken, out _);
        }

        return null;
    }

    /// <summary>
    /// Revokes the user's active session and refresh token in Redis and in the in-memory fallback.
    /// </summary>
    /// <param name="userId">The user whose session is revoked.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="ServiceUnavailableException">Redis is connected but the revoke command failed.</exception>
    public async Task RevokeSessionAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        // In-memory fallback first, so it is cleared even when Redis fails below
        if (_inMemorySessions.TryRemove(userId, out var session) && !string.IsNullOrWhiteSpace(session.RefreshToken))
        {
            _inMemoryRefreshTokens.TryRemove(session.RefreshToken, out _);
        }

        if (!_redis.IsConnected)
        {
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            var existingSession = await GetCurrentSessionAsync(userId, cancellationToken);

            if (existingSession != null && !string.IsNullOrWhiteSpace(existingSession.RefreshToken))
            {
                await db.KeyDeleteAsync($"{RefreshTokenPrefix}{existingSession.RefreshToken}");
            }

            await db.KeyDeleteAsync($"{SessionPrefix}{userId}");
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
