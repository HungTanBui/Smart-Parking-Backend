using System.Globalization;
using MassTransit;
using MediatR;
using SmartParking.Notification.Application.Features.Notifications.Commands.SendNotification;
using SmartParking.Shared.Contracts.Events.Booking;
using SmartParking.Shared.Contracts.Events.Notification;

namespace SmartParking.Notification.Infrastructure.Messaging;

/// <summary>
/// Stores and delivers a notification another service asked for over the bus. Same path as the gRPC Send call,
/// so validation and the DedupKey check make a redelivered message harmless.
/// </summary>
public class SendNotificationRequestedConsumer : IConsumer<SendNotificationRequested>
{
    private readonly ISender _sender;

    /// <summary>Creates the consumer.</summary>
    /// <param name="sender">MediatR sender.</param>
    public SendNotificationRequestedConsumer(ISender sender) => _sender = sender;

    /// <summary>Runs <see cref="SendNotificationCommand"/> for the message.</summary>
    /// <param name="context">The consume context.</param>
    public async Task Consume(ConsumeContext<SendNotificationRequested> context)
    {
        var m = context.Message;
        await _sender.Send(
            new SendNotificationCommand(m.UserId.ToString(), m.Category, m.Title, m.Body, m.LinkUrl, m.ReferenceId, m.DedupKey, m.SendEmail),
            context.CancellationToken);
    }
}

/// <summary>
/// Tells the payer that a booking payment went back to their wallet (booking saga, ADR-001).
/// </summary>
public class BookingRefundedConsumer : IConsumer<BookingRefundedEvent>
{
    private readonly ISender _sender;

    /// <summary>Creates the consumer.</summary>
    /// <param name="sender">MediatR sender.</param>
    public BookingRefundedConsumer(ISender sender) => _sender = sender;

    /// <summary>Builds and sends the refund notification; one per refunded payment.</summary>
    /// <param name="context">The consume context.</param>
    public async Task Consume(ConsumeContext<BookingRefundedEvent> context)
    {
        await _sender.Send(ToCommand(context.Message), context.CancellationToken);
    }

    /// <summary>The refund notification for an event.</summary>
    /// <param name="refund">The refund event.</param>
    /// <returns>The command.</returns>
    public static SendNotificationCommand ToCommand(BookingRefundedEvent refund) => new(
        refund.UserId.ToString(),
        "Payment",
        "Đã hoàn tiền vào ví",
        // Containers run with an invariant culture; vi-VN makes the amount read "50.000 đ".
        $"**{refund.Amount.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))} đ** của lượt đặt chỗ đã được hoàn vào ví SPACEIN của bạn.",
        "/wallet",
        refund.ReservationId.ToString(),
        $"refund:{refund.PaymentId}",
        SendEmail: true);
}
