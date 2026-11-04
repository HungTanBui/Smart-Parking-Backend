using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Infrastructure.Services;

/// <summary>
/// Cài đặt IBookingTimeoutService sử dụng Redis Key TTL để quản lý timeout 15 phút (US-4.3).
/// </summary>
public class RedisBookingTimeoutService : IBookingTimeoutService
{
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger<RedisBookingTimeoutService> _logger;

    public RedisBookingTimeoutService(
        ILogger<RedisBookingTimeoutService> logger,
        IConnectionMultiplexer? redis = null)
    {
        _logger = logger;
        _redis = redis;
    }

    /// <inheritdoc />
    public async Task SetTimeoutAsync(Guid reservationId, Guid slotId, TimeSpan duration, CancellationToken cancellationToken = default)
    {
        if (_redis == null || !_redis.IsConnected)
        {
            _logger.LogWarning("Redis không khả dụng. Bỏ qua ghi timeout key cho reservation {Id}.", reservationId);
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            var value = slotId.ToString();
            await db.StringSetAsync($"booking:timeout:{reservationId}", value, duration);
            await db.StringSetAsync($"reservation:timeout:{reservationId}", value, duration);
            _logger.LogInformation("Đã thiết lập Redis timeout {Duration}s cho reservation {Id}.", duration.TotalSeconds, reservationId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi khi thiết lập Redis timeout key cho reservation {Id}.", reservationId);
        }
    }

    /// <inheritdoc />
    public async Task ClearTimeoutAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        if (_redis == null || !_redis.IsConnected)
        {
            return;
        }

        try
        {
            var db = _redis.GetDatabase();
            await db.KeyDeleteAsync($"booking:timeout:{reservationId}");
            await db.KeyDeleteAsync($"reservation:timeout:{reservationId}");
            _logger.LogInformation("Đã xóa Redis timeout key cho reservation {Id}.", reservationId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi khi xóa Redis timeout key cho reservation {Id}.", reservationId);
        }
    }
}

