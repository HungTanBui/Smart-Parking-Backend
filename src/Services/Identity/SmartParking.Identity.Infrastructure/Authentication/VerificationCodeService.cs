using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Interfaces.Auth;
using StackExchange.Redis;

namespace SmartParking.Identity.Infrastructure.Authentication;

public class VerificationCodeService : IVerificationCodeService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<VerificationCodeService> _logger;
    private const string CodePrefix = "email_verification:";

    public VerificationCodeService(IConnectionMultiplexer redis, ILogger<VerificationCodeService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    public async Task SaveVerificationCodeAsync(string email, string code, TimeSpan expiry, CancellationToken cancellationToken = default)
    {
        var key = $"{CodePrefix}{email.Trim().ToLowerInvariant()}";
        var db = _redis.GetDatabase();

        try
        {
            await db.StringSetAsync(key, code, expiry);
            _logger.LogInformation("Saved verification code in Redis for {Email} with expiry of {ExpiryMinutes} minutes.",
                email, expiry.TotalMinutes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to store verification code in Redis for {Email}.", email);
            throw;
        }
    }

    public async Task<bool> ValidateAndConsumeCodeAsync(string email, string code, CancellationToken cancellationToken = default)
    {
        var key = $"{CodePrefix}{email.Trim().ToLowerInvariant()}";
        var db = _redis.GetDatabase();

        try
        {
            var cachedCode = await db.StringGetAsync(key);

            if (cachedCode.IsNullOrEmpty)
            {
                _logger.LogWarning("Verification code validation failed: code not found or expired in Redis for {Email}.", email);
                return false;
            }

            if (cachedCode.ToString() != code.Trim())
            {
                _logger.LogWarning("Verification code validation failed: code mismatch for {Email}.", email);
                return false;
            }

            // Successfully matched - delete code so it cannot be reused (one-time token)
            await db.KeyDeleteAsync(key);
            _logger.LogInformation("Verification code for {Email} was successfully verified and consumed from Redis.", email);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while validating verification code in Redis for {Email}.", email);
            return false;
        }
    }
}
