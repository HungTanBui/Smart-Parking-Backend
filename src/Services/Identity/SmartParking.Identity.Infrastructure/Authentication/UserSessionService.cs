using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Interfaces.Auth;
using StackExchange.Redis;

namespace SmartParking.Identity.Infrastructure.Authentication;

public class UserSessionService : IUserSessionService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<UserSessionService> _logger;
    private const string SessionPrefix = "session:user:";
    private const string RefreshTokenPrefix = "refresh_token:";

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
        var db = _redis.GetDatabase();
        var sessionId = Guid.NewGuid();

        try
        {
            // Revoke any previous refresh token mapping for this user
            var existingSession = await GetCurrentSessionAsync(userId, cancellationToken);
            if (existingSession != null && !string.IsNullOrWhiteSpace(existingSession.RefreshToken))
            {
                await db.KeyDeleteAsync($"{RefreshTokenPrefix}{existingSession.RefreshToken}");
            }

            var session = new UserSessionModel
            {
                SessionId = sessionId,
                IpAddress = ipAddress,
                DeviceInfo = deviceInfo,
                LoggedInAt = DateTime.UtcNow,
                RefreshToken = refreshToken,
                RefreshTokenExpiryTime = DateTime.UtcNow.Add(refreshTokenExpiry)
            };

            var sessionJson = JsonSerializer.Serialize(session);

            // Store active session and refresh token mapping in Redis
            var setSessionTask = db.StringSetAsync($"{SessionPrefix}{userId}", sessionJson, refreshTokenExpiry);
            var setRefreshTokenTask = db.StringSetAsync($"{RefreshTokenPrefix}{refreshToken}", userId.ToString(), refreshTokenExpiry);

            await Task.WhenAll(setSessionTask, setRefreshTokenTask);

            _logger.LogInformation("Single active session {SessionId} created in Redis for user {UserId}. IP: {IpAddress}, Device: {DeviceInfo}",
                sessionId, userId, ipAddress ?? "Unknown", deviceInfo ?? "Unknown");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create Redis session {SessionId} for user {UserId}.", sessionId, userId);
            throw;
        }

        return sessionId;
    }

    public async Task<bool> ValidateSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        try
        {
            var db = _redis.GetDatabase();
            var value = await db.StringGetAsync($"{SessionPrefix}{userId}");

            if (value.IsNullOrEmpty)
            {
                _logger.LogWarning("Session validation failed: no active session found in Redis for user {UserId}.", userId);
                return false;
            }

            var session = JsonSerializer.Deserialize<UserSessionModel>(value.ToString());
            if (session == null || session.SessionId != sessionId)
            {
                _logger.LogWarning("Session validation failed: token sessionId {TokenSessionId} != active sessionId {ActiveSessionId} for user {UserId}.",
                    sessionId, session?.SessionId, userId);
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while validating session {SessionId} for user {UserId} against Redis.", sessionId, userId);
            return false;
        }
    }

    public async Task<UserSessionModel?> GetCurrentSessionAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        try
        {
            var db = _redis.GetDatabase();
            var value = await db.StringGetAsync($"{SessionPrefix}{userId}");

            if (value.IsNullOrEmpty)
            {
                return null;
            }

            return JsonSerializer.Deserialize<UserSessionModel>(value.ToString());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while getting session for user {UserId} from Redis.", userId);
            return null;
        }
    }

    public async Task<Guid?> GetUserIdByRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        try
        {
            var db = _redis.GetDatabase();
            var userIdStr = await db.StringGetAsync($"{RefreshTokenPrefix}{refreshToken}");

            if (userIdStr.IsNullOrEmpty || !Guid.TryParse(userIdStr.ToString(), out var userId))
            {
                return null;
            }

            // Verify that this user's current session still uses this refresh token and is not expired
            var session = await GetCurrentSessionAsync(userId, cancellationToken);
            if (session == null || session.RefreshToken != refreshToken || session.RefreshTokenExpiryTime < DateTime.UtcNow)
            {
                return null;
            }

            return userId;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error resolving user ID from refresh token in Redis.");
            return null;
        }
    }

    public async Task RevokeSessionAsync(Guid userId, CancellationToken cancellationToken = default)
    {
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
            _logger.LogError(ex, "Error while revoking session for user {UserId} from Redis.", userId);
            throw;
        }
    }
}
