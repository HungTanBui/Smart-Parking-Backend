using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.API.BackgroundServices;

/// <summary>
/// Tác vụ nền tự động kiểm tra định kỳ và thu hồi các lượt đặt chỗ Pending đã quá hạn 15 phút,
/// trả ô đỗ về trạng thái Available và thông báo qua SignalR.
/// </summary>
public class ReservationExpirationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ReservationExpirationWorker> _logger;
    private readonly TimeSpan _period = TimeSpan.FromSeconds(30);

    public ReservationExpirationWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<ReservationExpirationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Vòng lặp thực thi tác vụ nền quét các lượt đặt chỗ quá hạn.
    /// </summary>
    /// <param name="stoppingToken">Token dừng service.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("ReservationExpirationWorker đã khởi động (chu kỳ {Period}s).", _period.TotalSeconds);

        using var timer = new PeriodicTimer(_period);

        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ProcessExpiredReservationsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi xảy ra trong quá trình quét lượt đặt chỗ quá hạn.");
            }
        }

        _logger.LogInformation("ReservationExpirationWorker đang dừng.");
    }

    /// <summary>
    /// Quét cơ sở dữ liệu và xử lý thu hồi các lượt đặt chỗ quá hạn 15 phút.
    /// </summary>
    /// <param name="cancellationToken">Token hủy tác vụ.</param>
    public async Task<int> ProcessExpiredReservationsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var reservationRepository = scope.ServiceProvider.GetRequiredService<IReservationRepository>();
        var slotRepository = scope.ServiceProvider.GetRequiredService<IParkingSlotRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var hubContext = scope.ServiceProvider.GetRequiredService<IHubContext<ParkingHub, IParkingHubClient>>();
        var redis = scope.ServiceProvider.GetService<IConnectionMultiplexer>();

        var now = DateTime.UtcNow;
        var expiredList = await reservationRepository.GetExpiredPendingReservationsAsync(now, limit: 50, cancellationToken);

        if (expiredList.Count == 0)
        {
            return 0;
        }

        _logger.LogInformation("Phát hiện {Count} lượt đặt chỗ quá hạn cần thu hồi.", expiredList.Count);

        foreach (var reservation in expiredList)
        {
            reservation.MarkAsExpired();
            reservationRepository.Update(reservation);

            // Thu hồi ô đỗ nếu vẫn đang bị khóa bởi lượt đặt chỗ này
            var slot = await slotRepository.GetByIdAsync(reservation.SlotId, cancellationToken);
            if (slot != null && slot.Status == SlotStatus.Reserved && slot.ReservedByUserId == reservation.UserId)
            {
                slot.MarkAsAvailable();
                await slotRepository.UpdateAsync(slot, cancellationToken);

                // Broadcast SignalR cập nhật trạng thái ô sang Available
                var slotDto = ParkingSlotDto.From(slot);
                await hubContext.Clients.Group($"floor_{slot.FloorId}").SlotStatusChanged(slotDto);
                await hubContext.Clients.All.SlotStatusChanged(slotDto);
            }

            // Dọn dẹp key timeout trong Redis
            if (redis != null && redis.IsConnected)
            {
                try
                {
                    var db = redis.GetDatabase();
                    await db.KeyDeleteAsync($"booking:timeout:{reservation.Id}");
                    await db.KeyDeleteAsync($"reservation:timeout:{reservation.Id}");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Không thể xóa Redis timeout key cho reservation {Id}.", reservation.Id);
                }
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Đã hoàn tất thu hồi {Count} lượt đặt chỗ quá hạn.", expiredList.Count);

        return expiredList.Count;
    }
}
