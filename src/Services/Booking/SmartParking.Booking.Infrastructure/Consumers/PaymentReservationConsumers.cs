using SmartParking.Booking.Application.Interfaces;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.ExpirePendingReservations;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ConfirmSubscriptionOrder;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Booking.Infrastructure.Consumers;

/// <summary>
/// Consumes <see cref="PaymentSucceededEvent"/> and idempotently confirms matching pending reservations.
/// </summary>
public sealed class PaymentSucceededReservationConsumer : IConsumer<PaymentSucceededEvent>
{
    private readonly ISender _sender;
    private readonly ILogger<PaymentSucceededReservationConsumer> _logger;
    private readonly IBookingEventPublisher _events;
    private readonly IPaymentStatusClient? _payments;

    /// <summary>
    /// Initializes a new instance of <see cref="PaymentSucceededReservationConsumer"/>.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="events">Booking integration event publisher.</param>
    /// <param name="payments">Optional synchronous Payment gRPC settlement client.</param>
    public PaymentSucceededReservationConsumer(
        ISender sender,
        ILogger<PaymentSucceededReservationConsumer> logger,
        IBookingEventPublisher events,
        IPaymentStatusClient? payments = null)
    {
        _sender = sender;
        _logger = logger;
        _events = events;
        _payments = payments;
    }

    /// <summary>
    /// Consumes <see cref="PaymentSucceededEvent"/>, confirming pending reservations or monthly subscription orders
    /// idempotently, or requesting refund settlement on rejection.
    /// </summary>
    /// <param name="context">MassTransit consume context.</param>
    public async Task Consume(ConsumeContext<PaymentSucceededEvent> context)
    {
        var message = context.Message;
        if (!Guid.TryParse(message.OrderReferenceId, out var orderId))
        {
            return;
        }

        var isBookingDeposit = string.Equals(message.PaymentType, "BookingDeposit", StringComparison.OrdinalIgnoreCase);
        var isSubscription = string.Equals(message.PaymentType, "MonthlySubscription", StringComparison.OrdinalIgnoreCase);
        // Only booking deposits and monthly subscription payments confirm Booking orders (F1).
        if (!isBookingDeposit && !isSubscription)
        {
            return;
        }

        if (isSubscription)
        {
            try
            {
                await _sender.Send(
                    new ConfirmSubscriptionOrderCommand(
                        orderId,
                        (long)Math.Round(message.Amount, MidpointRounding.AwayFromZero),
                        message.PaymentId),
                    context.CancellationToken);
                _logger.LogInformation(
                    "Confirmed subscription order {OrderId} via PaymentSucceededEvent ({PaymentId})",
                    orderId, message.PaymentId);
            }
            catch (NotFoundException)
            {
                // OrderReferenceId may not match a subscription order.
            }
            catch (BusinessRuleException ex)
            {
                _logger.LogInformation(
                    "PaymentSucceededEvent {PaymentId} not applied to subscription order {OrderId}: {Reason}",
                    message.PaymentId, orderId, ex.Message);
            }
            return;
        }

        try
        {
            await _sender.Send(
                new ConfirmReservationCommand(orderId, message.Amount, message.PaymentId, message.PaymentType),
                context.CancellationToken);
            _logger.LogInformation(
                "Confirmed reservation {ReservationId} via PaymentSucceededEvent ({PaymentId})",
                orderId, message.PaymentId);
        }
        catch (NotFoundException)
        {
            // OrderReferenceId may belong to another domain (e.g. session fee or top-up)
        }
        catch (BusinessRuleException ex)
        {
            // The money arrived for a booking that is cancelled, expired, mispriced or already paid (BUG-02, F3, F4).
            // Payment keeps the one deposit a confirmed booking owns and refunds the rest, so asking is always safe.
            _logger.LogInformation(
                "PaymentSucceededEvent {PaymentId} not applied to reservation {ReservationId}: {Reason}; refund requested",
                message.PaymentId, orderId, ex.Message);
            const string reason = "tiền về khi lượt đặt không còn chờ thanh toán";
            await _events.RequestRefundAsync(orderId, 100, reason, context.CancellationToken);
            if (_payments != null)
            {
                await _payments.SettleReservationDepositsAsync(orderId, 100, reason, context.CancellationToken);
            }
        }
    }
}

/// <summary>
/// Consumes <see cref="PaymentExpiredEvent"/> and triggers reservation expiration sweep.
/// </summary>
public sealed class PaymentExpiredReservationConsumer : IConsumer<PaymentExpiredEvent>
{
    private readonly ISender _sender;
    private readonly ILogger<PaymentExpiredReservationConsumer> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="PaymentExpiredReservationConsumer"/>.
    /// </summary>
    /// <param name="sender">MediatR sender.</param>
    /// <param name="logger">Logger.</param>
    public PaymentExpiredReservationConsumer(
        ISender sender,
        ILogger<PaymentExpiredReservationConsumer> logger)
    {
        _sender = sender;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<PaymentExpiredEvent> context)
    {
        var expiredCount = await _sender.Send(new ExpirePendingReservationsCommand(), context.CancellationToken);
        _logger.LogInformation(
            "Processed PaymentExpiredEvent ({PaymentId}); expired {Count} pending reservations.",
            context.Message.PaymentId, expiredCount);
    }
}

