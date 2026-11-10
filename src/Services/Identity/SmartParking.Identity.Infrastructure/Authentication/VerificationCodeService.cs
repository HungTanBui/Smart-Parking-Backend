using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Helpers;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Interfaces.Auth;
using StackExchange.Redis;

namespace SmartParking.Identity.Infrastructure.Authentication;

/// <summary>
/// Provides storage and validation for verification codes with rate-limiting / brute-force protection
/// backed by Redis and an in-memory concurrent store fallback.
/// </summary>
public class VerificationCodeService : IVerificationCodeService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<VerificationCodeService> _logger;
    private const string CodePrefix = "email_verification:";
    private const string AttemptPrefix = "otp_attempts:";
    private const int MaxFailedAttempts = 5;

    // Thread-safe in-memory fallback store when Redis is offline
    private static readonly ConcurrentDictionary<string, (string Code, DateTime Expiry)> _inMemoryStore = new();
    private static readonly ConcurrentDictionary<string, (int Count, DateTime Expiry)> _inMemoryAttempts = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="VerificationCodeService"/> class.
    /// </summary>
    /// <param name="redis">Redis connection multiplexer.</param>
    /// <param name="logger">Logger instance.</param>
    public VerificationCodeService(IConnectionMultiplexer redis, ILogger<VerificationCodeService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    /// <summary>
    /// Saves a verification code for the specified email/key with an expiration time,
    /// and resets any previous failed attempts.
    /// </summary>
    /// <param name="email">The email or target key.</param>
    /// <param name="code">The verification code.</param>
    /// <param name="expiry">The validity duration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public async Task SaveVerificationCodeAsync(string email, string code, TimeSpan expiry, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var key = $"{CodePrefix}{normalizedEmail}";
        var attemptKey = $"{AttemptPrefix}{normalizedEmail}";

        await ClearAttemptsAsync(attemptKey);

        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                await db.StringSetAsync(key, code, expiry);
                _logger.LogInformation("Saved verification code in Redis for {Email} with expiry of {ExpiryMinutes} minutes.",
                    EmailMasker.Mask(email), expiry.TotalMinutes);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis connection failed while saving code. Falling back to in-memory store for {Email}.", EmailMasker.Mask(email));
            }
        }
        else
        {
            _logger.LogWarning("Redis is not connected. Using in-memory store for verification code of {Email}.", EmailMasker.Mask(email));
        }

        // In-memory fallback
        _inMemoryStore[key] = (code, DateTime.UtcNow.Add(expiry));
    }

    /// <summary>
    /// Validates the provided code and, if valid, consumes (deletes) it.
    /// Tracks failed attempts and invalidates the code if the limit is exceeded.
    /// </summary>
    /// <param name="email">The email or target key.</param>
    /// <param name="code">The code to validate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if the code was valid and consumed; otherwise, false.</returns>
    public async Task<bool> ValidateAndConsumeCodeAsync(string email, string code, CancellationToken cancellationToken = default)
    {
        return await ValidateInternalAsync(email, code, consumeOnSuccess: true, cancellationToken);
    }

    /// <summary>
    /// Validates the provided code without consuming it (read-only verification).
    /// Tracks failed attempts and invalidates the code if the limit is exceeded.
    /// </summary>
    /// <param name="email">The email or target key.</param>
    /// <param name="code">The code to validate.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if the code is valid; otherwise, false.</returns>
    public async Task<bool> ValidateCodeAsync(string email, string code, CancellationToken cancellationToken = default)
    {
        return await ValidateInternalAsync(email, code, consumeOnSuccess: false, cancellationToken);
    }

    /// <summary>
    /// Internal validation logic that handles attempt counting, invalidation, and consumption.
    /// </summary>
    /// <param name="email">Target email or key.</param>
    /// <param name="code">Code to compare against.</param>
    /// <param name="consumeOnSuccess">Whether to delete the code on successful verification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if valid; otherwise, false.</returns>
    private async Task<bool> ValidateInternalAsync(string email, string code, bool consumeOnSuccess, CancellationToken cancellationToken)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();
        var key = $"{CodePrefix}{normalizedEmail}";
        var attemptKey = $"{AttemptPrefix}{normalizedEmail}";

        var currentAttempts = await GetFailedAttemptsAsync(attemptKey);
        if (currentAttempts >= MaxFailedAttempts)
        {
            await InvalidateCodeAsync(key);
            _logger.LogWarning("Verification code for {Email} was invalidated due to exceeding maximum failed attempts.", EmailMasker.Mask(email));
            throw new TooManyRequestsException(ErrorCodes.VerificationCodeTooManyAttempts, AuthMessages.VerificationCodeTooManyAttempts);
        }

        string? existingCode = null;

        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var cachedCode = await db.StringGetAsync(key);
                if (!cachedCode.IsNullOrEmpty)
                {
                    existingCode = cachedCode.ToString();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error while reading code for {Email}. Falling back to in-memory store.", EmailMasker.Mask(email));
            }
        }

        if (existingCode == null && _inMemoryStore.TryGetValue(key, out var entry))
        {
            if (entry.Expiry >= DateTime.UtcNow)
            {
                existingCode = entry.Code;
            }
            else
            {
                _inMemoryStore.TryRemove(key, out _);
            }
        }

        if (existingCode == null)
        {
            _logger.LogWarning("Verification code validation failed: code not found or expired for {Email}.", EmailMasker.Mask(email));
            return false;
        }

        if (existingCode == code.Trim())
        {
            await ClearAttemptsAsync(attemptKey);
            if (consumeOnSuccess)
            {
                await InvalidateCodeAsync(key);
                _logger.LogInformation("Verification code for {Email} was successfully verified and consumed.", EmailMasker.Mask(email));
            }
            else
            {
                _logger.LogInformation("Verification code for {Email} matched (read-only validate).", EmailMasker.Mask(email));
            }
            return true;
        }

        // Mismatch - record failed attempt
        var newAttempts = await IncrementFailedAttemptsAsync(attemptKey);
        _logger.LogWarning("Verification code validation failed: code mismatch for {Email}. Attempt {AttemptCount}/{MaxAttempts}.",
            EmailMasker.Mask(email), newAttempts, MaxFailedAttempts);

        if (newAttempts >= MaxFailedAttempts)
        {
            await InvalidateCodeAsync(key);
            _logger.LogWarning("Verification code for {Email} invalidated after {Attempts} failed attempts.", EmailMasker.Mask(email), newAttempts);
            throw new TooManyRequestsException(ErrorCodes.VerificationCodeTooManyAttempts, AuthMessages.VerificationCodeTooManyAttempts);
        }

        return false;
    }

    /// <summary>
    /// Retrieves current failed attempts count from Redis or in-memory fallback.
    /// </summary>
    private async Task<int> GetFailedAttemptsAsync(string attemptKey)
    {
        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var val = await db.StringGetAsync(attemptKey);
                if (val.HasValue && int.TryParse((string?)val, out var count))
                {
                    return count;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error while reading attempts for key {Key}.", EmailMasker.Mask(attemptKey));
            }
        }

        if (_inMemoryAttempts.TryGetValue(attemptKey, out var entry) && entry.Expiry >= DateTime.UtcNow)
        {
            return entry.Count;
        }

        return 0;
    }

    /// <summary>
    /// Increments failed attempts counter in Redis or in-memory fallback.
    /// </summary>
    private async Task<int> IncrementFailedAttemptsAsync(string attemptKey)
    {
        var expiry = TimeSpan.FromMinutes(15);
        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var count = (int)await db.StringIncrementAsync(attemptKey);
                if (count == 1)
                {
                    await db.KeyExpireAsync(attemptKey, expiry);
                }
                return count;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error while incrementing attempts for key {Key}.", EmailMasker.Mask(attemptKey));
            }
        }

        var updated = _inMemoryAttempts.AddOrUpdate(
            attemptKey,
            _ => (1, DateTime.UtcNow.Add(expiry)),
            (_, existing) => (existing.Count + 1, DateTime.UtcNow.Add(expiry)));

        return updated.Count;
    }

    /// <summary>
    /// Clears failed attempts counter.
    /// </summary>
    private async Task ClearAttemptsAsync(string attemptKey)
    {
        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                await db.KeyDeleteAsync(attemptKey);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error while clearing attempts for key {Key}.", EmailMasker.Mask(attemptKey));
            }
        }

        _inMemoryAttempts.TryRemove(attemptKey, out _);
    }

    /// <summary>
    /// Permanently removes a verification code from both stores.
    /// </summary>
    private async Task InvalidateCodeAsync(string key)
    {
        if (_redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                await db.KeyDeleteAsync(key);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis error while deleting code for key {Key}.", EmailMasker.Mask(key));
            }
        }

        _inMemoryStore.TryRemove(key, out _);
    }
}
