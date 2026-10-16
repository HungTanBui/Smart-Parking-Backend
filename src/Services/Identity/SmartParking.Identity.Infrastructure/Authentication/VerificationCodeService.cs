using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Interfaces.Auth;
using StackExchange.Redis;

namespace SmartParking.Identity.Infrastructure.Authentication;

public class VerificationCodeService : IVerificationCodeService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<VerificationCodeService> _logger;
    private const string CodePrefix = "email_verification:";

    // Thread-safe in-memory fallback store when Redis is offline
    private static readonly ConcurrentDictionary<string, (string Code, DateTime Expiry)> _inMemoryStore = new();

    public VerificationCodeService(IConnectionMultiplexer redis, ILogger<VerificationCodeService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    public async Task SaveVerificationCodeAsync(string email, string code, TimeSpan expiry, CancellationToken cancellationToken = default)
    {
        var key = $"{CodePrefix}{email.Trim().ToLowerInvariant()}";

        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                await db.StringSetAsync(key, code, expiry);
                _logger.LogInformation("Saved verification code in Redis for {Email} with expiry of {ExpiryMinutes} minutes.",
                    email, expiry.TotalMinutes);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis connection failed while saving code. Falling back to in-memory store for {Email}.", email);
            }
        }
        else
        {
            _logger.LogWarning("Redis is not connected. Using in-memory store for verification code of {Email}.", email);
        }

        // In-memory fallback
        _inMemoryStore[key] = (code, DateTime.UtcNow.Add(expiry));
    }

    public async Task<bool> ValidateAndConsumeCodeAsync(string email, string code, CancellationToken cancellationToken = default)
    {
        var key = $"{CodePrefix}{email.Trim().ToLowerInvariant()}";

        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var cachedCode = await db.StringGetAsync(key);

                if (!cachedCode.IsNullOrEmpty)
                {
                    if (cachedCode.ToString() == code.Trim())
                    {
                        await db.KeyDeleteAsync(key);
                        _logger.LogInformation("Verification code for {Email} was successfully verified and consumed from Redis.", email);
                        return true;
                    }

                    _logger.LogWarning("Verification code validation failed: code mismatch for {Email}.", email);
                    return false;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error during validation. Checking in-memory store for {Email}.", email);
            }
        }

        // In-memory fallback check
        if (_inMemoryStore.TryGetValue(key, out var entry))
        {
            if (entry.Expiry < DateTime.UtcNow)
            {
                _inMemoryStore.TryRemove(key, out _);
                _logger.LogWarning("Verification code validation failed: code expired in in-memory store for {Email}.", email);
                return false;
            }

            if (entry.Code == code.Trim())
            {
                _inMemoryStore.TryRemove(key, out _);
                _logger.LogInformation("Verification code for {Email} was successfully verified and consumed from in-memory store.", email);
                return true;
            }

            _logger.LogWarning("Verification code validation failed: code mismatch in in-memory store for {Email}.", email);
            return false;
        }

        _logger.LogWarning("Verification code validation failed: code not found or expired for {Email}.", email);
        return false;
    }

    public async Task<bool> ValidateCodeAsync(string email, string code, CancellationToken cancellationToken = default)
    {
        var key = $"{CodePrefix}{email.Trim().ToLowerInvariant()}";

        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var cachedCode = await db.StringGetAsync(key);

                if (!cachedCode.IsNullOrEmpty)
                {
                    if (cachedCode.ToString() == code.Trim())
                    {
                        _logger.LogInformation("Verification code for {Email} matched in Redis (read-only validate).", email);
                        return true;
                    }

                    _logger.LogWarning("Verification code mismatch in Redis for {Email}.", email);
                    return false;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error during read-only validate. Checking in-memory store for {Email}.", email);
            }
        }

        // In-memory fallback check
        if (_inMemoryStore.TryGetValue(key, out var entry))
        {
            if (entry.Expiry < DateTime.UtcNow)
            {
                _logger.LogWarning("Verification code expired in in-memory store for {Email}.", email);
                return false;
            }

            if (entry.Code == code.Trim())
            {
                _logger.LogInformation("Verification code for {Email} matched in in-memory store (read-only validate).", email);
                return true;
            }

            _logger.LogWarning("Verification code mismatch in in-memory store for {Email}.", email);
            return false;
        }

        _logger.LogWarning("Verification code not found or expired for {Email}.", email);
        return false;
    }
}
