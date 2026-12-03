using MassTransit;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Shared.Contracts.Events.Booking;

namespace SmartParking.Payment.Infrastructure.Consumers;

/// <summary>
/// Settles a reservation's deposits when Booking will not honour it (cancelled, expired, paid twice).
/// Refunds are keyed by payment reference, so redelivery or a parallel refund path credits once.
/// </summary>
public sealed class ReservationRefundRequestedConsumer(
    IReservationRefundService refunds,
    ILogger<ReservationRefundRequestedConsumer> logger) : IConsumer<ReservationRefundRequestedEvent>
{
    public async Task Consume(ConsumeContext<ReservationRefundRequestedEvent> context)
    {
        var message = context.Message;
        var refunded = await refunds.SettleAsync(message.ReservationId, message.RefundPercent, message.Reason, context.CancellationToken);
        logger.LogInformation("Reservation {ReservationId} settled: {Amount} VND refunded ({Percent}%, {Reason})",
            message.ReservationId, refunded, message.RefundPercent, message.Reason);
    }
}
