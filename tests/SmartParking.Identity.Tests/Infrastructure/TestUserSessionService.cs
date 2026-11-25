using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Infrastructure.Authentication;
using StackExchange.Redis;

namespace SmartParking.Identity.Tests.Infrastructure;

/// <summary>
/// Test-only decorator for <see cref="IUserSessionService"/> used by <see cref="IdentityApiFactory"/>
/// when Redis is not running on the test machine, while delegating to the real <see cref="UserSessionService"/>
/// whenever Redis is connected.
/// </summary>
public sealed class TestUserSessionService : IUserSessionService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly UserSessionService _redisService;
    private readonly ConcurrentDictionary<Guid, UserSessionModel> _sessions = new();
    private readonly ConcurrentDictionary<string, Guid> _refreshTokens = new();

    public TestUserSessionService(IConnectionMultiplexer redis)
    {
        _redis = redis;
        _redisService = new UserSessionService(redis, NullLogger<UserSessionService>.Instance);
    }

    public Task<Guid> CreateSessionAsync(
        Guid userId,
        string? ipAddress,
        string? deviceInfo,
        string refreshToken,
        TimeSpan sessionExpiry,
        TimeSpan refreshTokenExpiry,
        CancellationToken cancellationToken = default)
    {
        if (_redis.IsConnected)
        {
            return _redisService.CreateSessionAsync(userId, ipAddress, deviceInfo, refreshToken, sessionExpiry, refreshTokenExpiry, cancellationToken);
        }

        var sessionId = Guid.NewGuid();
        if (_sessions.TryGetValue(userId, out var oldSession) && !string.IsNullOrWhiteSpace(oldSession.RefreshToken))
        {
            _refreshTokens.TryRemove(oldSession.RefreshToken, out _);
        }

        _sessions[userId] = new UserSessionModel
        {
            SessionId = sessionId,
            IpAddress = ipAddress,
            DeviceInfo = deviceInfo,
            LoggedInAt = DateTime.UtcNow,
            RefreshToken = refreshToken,
            RefreshTokenExpiryTime = DateTime.UtcNow.Add(refreshTokenExpiry)
        };
        _refreshTokens[refreshToken] = userId;
        return Task.FromResult(sessionId);
    }

    public Task<bool> ValidateSessionAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (_redis.IsConnected)
        {
            return _redisService.ValidateSessionAsync(userId, sessionId, cancellationToken);
        }

        return Task.FromResult(
            _sessions.TryGetValue(userId, out var s) &&
            s.SessionId == sessionId &&
            s.RefreshTokenExpiryTime >= DateTime.UtcNow);
    }

    public Task<UserSessionModel?> GetCurrentSessionAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (_redis.IsConnected)
        {
            return _redisService.GetCurrentSessionAsync(userId, cancellationToken);
        }

        if (_sessions.TryGetValue(userId, out var s))
        {
            if (s.RefreshTokenExpiryTime >= DateTime.UtcNow)
            {
                return Task.FromResult<UserSessionModel?>(s);
            }

            _sessions.TryRemove(userId, out _);
        }

        return Task.FromResult<UserSessionModel?>(null);
    }

    public Task<Guid?> GetUserIdByRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        if (_redis.IsConnected)
        {
            return _redisService.GetUserIdByRefreshTokenAsync(refreshToken, cancellationToken);
        }

        if (_refreshTokens.TryGetValue(refreshToken, out var userId) &&
            _sessions.TryGetValue(userId, out var s) &&
            s.RefreshToken == refreshToken &&
            s.RefreshTokenExpiryTime >= DateTime.UtcNow)
        {
            return Task.FromResult<Guid?>(userId);
        }

        _refreshTokens.TryRemove(refreshToken, out _);
        return Task.FromResult<Guid?>(null);
    }

    public Task RevokeSessionAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (_redis.IsConnected)
        {
            return _redisService.RevokeSessionAsync(userId, cancellationToken);
        }

        if (_sessions.TryRemove(userId, out var s) && !string.IsNullOrWhiteSpace(s.RefreshToken))
        {
            _refreshTokens.TryRemove(s.RefreshToken, out _);
        }

        return Task.CompletedTask;
    }
}

