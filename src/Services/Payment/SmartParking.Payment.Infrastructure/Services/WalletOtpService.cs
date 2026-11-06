using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using StackExchange.Redis;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Quản lý sinh, lưu trữ và xác thực mã OTP cho ví người dùng (hỗ trợ Redis và fallback bộ nhớ in-memory).
/// </summary>
public class WalletOtpService : IWalletOtpService
{
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger<WalletOtpService> _logger;

    private const string CodePrefix = "wallet_otp:";
    private const string AttemptPrefix = "wallet_otp_attempts:";
    private const int MaxAttempts = 5;

    // In-memory fallback
    private static readonly ConcurrentDictionary<string, (string Otp, DateTime Expiry)> _inMemoryStore = new();
    private static readonly ConcurrentDictionary<string, (int Count, DateTime Expiry)> _inMemoryAttempts = new();

    public WalletOtpService(ILogger<WalletOtpService> logger, IConnectionMultiplexer? redis = null)
    {
        _logger = logger;
        _redis = redis;
    }

    public async Task SaveOtpAsync(Guid userId, string otp, TimeSpan expiry, CancellationToken cancellationToken = default)
    {
        var key = $"{CodePrefix}{userId:N}";
        var attemptKey = $"{AttemptPrefix}{userId:N}";

        // Reset bộ đếm số lần sai
        _inMemoryAttempts.TryRemove(attemptKey, out _);

        if (_redis != null && _redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                await db.KeyDeleteAsync(attemptKey);
                await db.StringSetAsync(key, otp, expiry);
                _logger.LogInformation("Đã lưu mã OTP cho người dùng {UserId} vào Redis (hết hạn sau {ExpiryMinutes} phút).", userId, expiry.TotalMinutes);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Lỗi khi lưu OTP vào Redis cho {UserId}. Chuyển sang lưu bộ nhớ tạm.", userId);
            }
        }

        var expiryTime = DateTime.UtcNow.Add(expiry);
        _inMemoryStore[key] = (otp, expiryTime);
        _logger.LogInformation("Đã lưu mã OTP cho người dùng {UserId} vào in-memory store.", userId);
    }

    public async Task<bool> ValidateAndConsumeOtpAsync(Guid userId, string otp, CancellationToken cancellationToken = default)
    {
        var key = $"{CodePrefix}{userId:N}";
        var attemptKey = $"{AttemptPrefix}{userId:N}";

        var remaining = await GetRemainingAttemptsAsync(userId, cancellationToken);
        if (remaining <= 0)
        {
            _logger.LogWarning("Mã OTP của {UserId} đã vượt quá số lần thử tối đa.", userId);
            return false;
        }

        string? storedOtp = null;

        if (_redis != null && _redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var redisVal = await db.StringGetAsync(key);
                if (redisVal.HasValue)
                {
                    storedOtp = redisVal.ToString();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Lỗi đọc OTP từ Redis cho {UserId}. Kiểm tra in-memory store.", userId);
            }
        }

        if (storedOtp == null && _inMemoryStore.TryGetValue(key, out var inMem))
        {
            if (DateTime.UtcNow <= inMem.Expiry)
            {
                storedOtp = inMem.Otp;
            }
            else
            {
                _inMemoryStore.TryRemove(key, out _);
            }
        }

        if (string.IsNullOrEmpty(storedOtp))
        {
            _logger.LogInformation("Không tìm thấy mã OTP hoặc mã đã hết hạn cho {UserId}.", userId);
            return false;
        }

        if (string.Equals(storedOtp, otp.Trim(), StringComparison.Ordinal))
        {
            // Xác thực thành công -> Hủy mã OTP và bộ đếm
            if (_redis != null && _redis.IsConnected)
            {
                try
                {
                    var db = _redis.GetDatabase();
                    await db.KeyDeleteAsync(key);
                    await db.KeyDeleteAsync(attemptKey);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Lỗi xóa OTP sau xác thực trên Redis cho {UserId}.", userId);
                }
            }

            _inMemoryStore.TryRemove(key, out _);
            _inMemoryAttempts.TryRemove(attemptKey, out _);
            return true;
        }

        // Nhập sai -> tăng số lần thử
        await IncrementFailedAttemptAsync(userId, cancellationToken);
        return false;
    }

    public async Task<int> GetRemainingAttemptsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var attemptKey = $"{AttemptPrefix}{userId:N}";

        if (_redis != null && _redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var val = await db.StringGetAsync(attemptKey);
                if (val.HasValue && int.TryParse(val.ToString(), out var count))
                {
                    return Math.Max(0, MaxAttempts - count);
                }
                return MaxAttempts;
            }
            catch
            {
                // Fallback to in-memory
            }
        }

        if (_inMemoryAttempts.TryGetValue(attemptKey, out var memVal))
        {
            if (DateTime.UtcNow <= memVal.Expiry)
            {
                return Math.Max(0, MaxAttempts - memVal.Count);
            }
            _inMemoryAttempts.TryRemove(attemptKey, out _);
        }

        return MaxAttempts;
    }

    private async Task IncrementFailedAttemptAsync(Guid userId, CancellationToken cancellationToken)
    {
        var attemptKey = $"{AttemptPrefix}{userId:N}";
        var expiry = TimeSpan.FromMinutes(10);

        if (_redis != null && _redis.IsConnected)
        {
            try
            {
                var db = _redis.GetDatabase();
                var newCount = await db.StringIncrementAsync(attemptKey);
                if (newCount == 1)
                {
                    await db.KeyExpireAsync(attemptKey, expiry);
                }
                return;
            }
            catch
            {
                // Fallback to in-memory
            }
        }

        _inMemoryAttempts.AddOrUpdate(
            attemptKey,
            _ => (1, DateTime.UtcNow.Add(expiry)),
            (_, existing) => (existing.Count + 1, DateTime.UtcNow.Add(expiry)));
    }
}

