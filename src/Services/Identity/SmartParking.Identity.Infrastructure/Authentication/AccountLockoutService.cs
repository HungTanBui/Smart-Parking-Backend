using SmartParking.Shared.Contracts.Auditing;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Interfaces.Auth;
using StackExchange.Redis;

namespace SmartParking.Identity.Infrastructure.Authentication;

/// <summary>
/// Implements account lockout protection using Redis with an in-memory concurrent fallback.
/// </summary>
public class AccountLockoutService : IAccountLockoutService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<AccountLockoutService> _logger;

    private const string FailCountPrefix = "login_fail_count:";
    private const string LockoutPrefix = "login_lockout:";
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    // Thread-safe in-memory fallback stores when Redis is offline
    private static readonly ConcurrentDictionary<string, (int Count, DateTime Expiry)> _inMemoryFailures = new();
    private static readonly ConcurrentDictionary<string, DateTime> _inMemoryLockouts = new();

    /// <summary>
    /// Initializes a new instance of the AccountLockoutService class.
    /// </summary>
    /// <param name="redis">The Redis connection multiplexer.</param>
    /// <param name="logger">The logger instance.</param>
    public AccountLockoutService(IConnectionMultiplexer redis, ILogger<AccountLockoutService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<bool> IsLockedOutAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var lockKey = $"{LockoutPrefix}{normalizedEmail}";

        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var isLocked = await db.KeyExistsAsync(lockKey);
                if (isLocked)
                {
                    _logger.LogWarning("Account {Email} is currently locked out in Redis.", PiiMask.Email(normalizedEmail));
                    return true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error checking lockout. Checking in-memory store for {Email}.", PiiMask.Email(normalizedEmail));
            }
        }

        if (_inMemoryLockouts.TryGetValue(normalizedEmail, out var lockExpiry))
        {
            if (lockExpiry > DateTime.UtcNow)
            {
                _logger.LogWarning("Account {Email} is currently locked out in in-memory store.", PiiMask.Email(normalizedEmail));
                return true;
            }

            _inMemoryLockouts.TryRemove(normalizedEmail, out _);
        }

        return false;
    }

    /// <inheritdoc />
    public async Task<bool> RecordFailedAttemptAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var countKey = $"{FailCountPrefix}{normalizedEmail}";
        var lockKey = $"{LockoutPrefix}{normalizedEmail}";

        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var attempts = await db.StringIncrementAsync(countKey);
                if (attempts == 1)
                {
                    await db.KeyExpireAsync(countKey, LockoutDuration);
                }

                if (attempts >= MaxFailedAttempts)
                {
                    await db.StringSetAsync(lockKey, "locked", LockoutDuration);
                    await db.KeyDeleteAsync(countKey);
                    _logger.LogWarning("Account {Email} has reached {MaxAttempts} failed login attempts and is now locked out for {Minutes} minutes in Redis.",
                        PiiMask.Email(normalizedEmail), MaxFailedAttempts, LockoutDuration.TotalMinutes);
                    return true;
                }

                _logger.LogInformation("Account {Email} recorded failed login attempt ({Attempts}/{MaxAttempts}) in Redis.",
                    PiiMask.Email(normalizedEmail), attempts, MaxFailedAttempts);
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error recording failed attempt. Falling back to in-memory store for {Email}.", PiiMask.Email(normalizedEmail));
            }
        }

        // In-memory fallback
        var now = DateTime.UtcNow;
        var current = _inMemoryFailures.AddOrUpdate(
            normalizedEmail,
            _ => (1, now.Add(LockoutDuration)),
            (_, existing) => existing.Expiry < now
                ? (1, now.Add(LockoutDuration))
                : (existing.Count + 1, existing.Expiry));

        if (current.Count >= MaxFailedAttempts)
        {
            _inMemoryLockouts[normalizedEmail] = now.Add(LockoutDuration);
            _inMemoryFailures.TryRemove(normalizedEmail, out _);
            _logger.LogWarning("Account {Email} locked out for {Minutes} minutes in in-memory store.",
                PiiMask.Email(normalizedEmail), LockoutDuration.TotalMinutes);
            return true;
        }

        return false;
    }

    /// <inheritdoc />
    public async Task ResetFailedAttemptsAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var countKey = $"{FailCountPrefix}{normalizedEmail}";
        var lockKey = $"{LockoutPrefix}{normalizedEmail}";

        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                await db.KeyDeleteAsync(new RedisKey[] { countKey, lockKey });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error resetting failed attempts for {Email}.", PiiMask.Email(normalizedEmail));
            }
        }

        _inMemoryFailures.TryRemove(normalizedEmail, out _);
        _inMemoryLockouts.TryRemove(normalizedEmail, out _);
    }
}
