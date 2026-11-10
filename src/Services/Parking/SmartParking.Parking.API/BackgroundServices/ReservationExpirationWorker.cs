using Microsoft.AspNetCore.SignalR;
using SmartParking.Parking.API.Hubs;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Reservations;
using SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Parking.Application.Interfaces;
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
    /// <summary>How long past the hold a reservation stays pending while Payment cannot be reached.</summary>
    public const int PaymentOutageGraceMinutes = 15;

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

        var now = DateTime.UtcNow;
        var expiredList = await reservationRepository.GetExpiredPendingReservationsAsync(now, limit: 50, cancellationToken);

        if (expiredList.Count == 0)
        {
            return 0;
        }

        _logger.LogInformation("Phát hiện {Count} lượt đặt chỗ quá hạn cần thu hồi.", expiredList.Count);

        var payments = scope.ServiceProvider.GetRequiredService<IPaymentStatusClient>();
        var paymentDown = false;
        var notifications = new List<NotificationMessage>();
        foreach (var reservation in expiredList)
        {
            // A payment can land after the hold ends (slow IPN, user on the bank app); never expire a paid booking.
            PaymentStatusInfo? payment = null;
            if (!paymentDown)
            {
                try
                {
                    payment = await payments.GetLatestForReservationAsync(reservation.Id, cancellationToken);
                }
                catch (ServiceUnavailableException)
                {
                    paymentDown = true; // One timeout is enough; don't spend 3 s per reservation for the rest of the batch.
                }
            }

            if (paymentDown)
            {
                // Unknown payment state: wait a grace period, then free the slot anyway so an outage can't hold it forever.
                if (now < reservation.HoldExpiresAt.AddMinutes(PaymentOutageGraceMinutes))
                {
                    continue;
                }
                _logger.LogWarning("Reservation {ReservationId} expired while Payment was unreachable; check for a late payment to refund", reservation.Id);
            }
            else if (PaymentCheck.IsPaidInFull(payment, reservation))
            {
                if (await PaymentCheck.TryConfirmAsync(reservation, reservationRepository, slotRepository, cancellationToken))
                {
                    notifications.Add(ReservationNotifications.Confirmed(reservation));
                    continue;
                }
                _logger.LogWarning("Reservation {ReservationId} was paid after its hold lapsed and the slot is booked by someone else; refund needed", reservation.Id);
            }

            reservation.MarkAsExpired();
            reservationRepository.Update(reservation);
            notifications.Add(ReservationNotifications.Expired(reservation));

            // Thu hồi ô đỗ nếu vẫn đang bị khóa bởi lượt đặt chỗ này
            var slot = await slotRepository.GetByIdAsync(reservation.SlotId, cancellationToken);
            if (slot != null && SlotAvailability.IsHeldBy(slot, reservation))
            {
                slot.MarkAsAvailable();
                await slotRepository.UpdateAsync(slot, cancellationToken);

                // Broadcast SignalR cập nhật trạng thái ô sang Available
                var slotDto = ParkingSlotDto.From(slot);
                await hubContext.Clients.Group($"floor_{slot.FloorId}").SlotStatusChanged(slotDto);
                await hubContext.Clients.All.SlotStatusChanged(slotDto);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Only after the batch is committed, so a failed save never tells users their booking expired.
        var sender = scope.ServiceProvider.GetRequiredService<INotificationSender>();
        foreach (var message in notifications)
        {
            await sender.SendAsync(message, cancellationToken);
        }
        _logger.LogInformation("Đã hoàn tất thu hồi {Count} lượt đặt chỗ quá hạn.", expiredList.Count);

        return expiredList.Count;
    }
}

