using SmartParking.Booking.Application.Interfaces;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.ExpirePendingReservations;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ConfirmSubscriptionOrder;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ExpirePendingSubscriptions;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Booking.Infrastructure.Consumers;

/// <summary>
/// Consumes <see cref="PaymentSucceededEvent"/> and idempotently confirms matching pending reservations
/// or monthly subscription orders.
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
    /// <returns>A task representing the asynchronous consume operation.</returns>
    public async Task Consume(ConsumeContext<PaymentSucceededEvent> context)
    {
        var message = context.Message;
        var isBookingDeposit = string.Equals(message.PaymentType, "BookingDeposit", StringComparison.OrdinalIgnoreCase);
        var isSubscription = string.Equals(message.PaymentType, "MonthlySubscription", StringComparison.OrdinalIgnoreCase);

        // Only a booking deposit or monthly subscription payment confirms Booking entities; a top-up or session fee must not (F1).
        if ((!isBookingDeposit && !isSubscription) || !Guid.TryParse(message.OrderReferenceId, out var targetId))
        {
            return;
        }

        var roundedAmount = (long)Math.Round(message.Amount, 0, MidpointRounding.AwayFromZero);

        if (isSubscription)
        {
            try
            {
                await _sender.Send(
                    new ConfirmSubscriptionOrderCommand(targetId, roundedAmount, message.PaymentId),
                    context.CancellationToken);
                _logger.LogInformation(
                    "Confirmed subscription order {OrderId} via PaymentSucceededEvent ({PaymentId})",
                    targetId, message.PaymentId);
            }
            catch (NotFoundException)
            {
                // OrderReferenceId may belong to another domain
            }
            catch (BusinessRuleException ex)
            {
                _logger.LogInformation(
                    "PaymentSucceededEvent {PaymentId} not applied to subscription order {OrderId}: {Reason}; refund requested",
                    message.PaymentId, targetId, ex.Message);
                await RequestRefundAndSettleAsync(
                    targetId,
                    "tiền về khi đơn vé tháng không còn chờ thanh toán",
                    context.CancellationToken);
            }

            return;
        }

        try
        {
            try
            {
                await _sender.Send(
                    new ConfirmReservationCommand(targetId, message.Amount, message.PaymentId, message.PaymentType),
                    context.CancellationToken);
                _logger.LogInformation(
                    "Confirmed reservation {ReservationId} via PaymentSucceededEvent ({PaymentId})",
                    targetId, message.PaymentId);
            }
            catch (NotFoundException)
            {
                // Wallet payments store PaymentType = BookingDeposit even when paying for a SubscriptionOrder.Id.
                try
                {
                    await _sender.Send(
                        new ConfirmSubscriptionOrderCommand(targetId, roundedAmount, message.PaymentId),
                        context.CancellationToken);
                    _logger.LogInformation(
                        "Confirmed subscription order {OrderId} via BookingDeposit PaymentSucceededEvent ({PaymentId})",
                        targetId, message.PaymentId);
                }
                catch (NotFoundException)
                {
                    // OrderReferenceId may belong to another domain (e.g. session fee or top-up)
                }
            }
        }
        catch (BusinessRuleException ex)
        {
            // The money arrived for a booking or subscription order that is cancelled, expired, mispriced or already paid (BUG-02, F3, F4).
            // Payment keeps the one deposit owned and refunds the rest, so asking is always safe.
            _logger.LogInformation(
                "PaymentSucceededEvent {PaymentId} not applied to target {TargetId}: {Reason}; refund requested",
                message.PaymentId, targetId, ex.Message);
            await RequestRefundAndSettleAsync(
                targetId,
                "tiền về khi lượt đặt không còn chờ thanh toán",
                context.CancellationToken);
        }
    }

    /// <summary>
    /// Publishes an outbox refund event and triggers synchronous deposit settlement when Payment Service rejects a payment.
    /// </summary>
    /// <param name="targetId">Target reservation or subscription order identifier.</param>
    /// <param name="reason">Human-readable refund reason.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous refund dispatch operation.</returns>
    private async Task RequestRefundAndSettleAsync(Guid targetId, string reason, CancellationToken cancellationToken)
    {
        await _events.RequestRefundAsync(targetId, 100, reason, cancellationToken);
        if (_payments != null)
        {
            await _payments.SettleReservationDepositsAsync(targetId, 100, reason, cancellationToken);
        }
    }
}

/// <summary>
/// Consumes <see cref="PaymentExpiredEvent"/> and triggers reservation and subscription expiration sweeps.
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

    /// <summary>
    /// Processes expired pending payments by sweeping lapsed reservations and subscription holds.
    /// </summary>
    /// <param name="context">MassTransit consume context.</param>
    /// <returns>A task representing the asynchronous consume operation.</returns>
    public async Task Consume(ConsumeContext<PaymentExpiredEvent> context)
    {
        var expiredCount = await _sender.Send(new ExpirePendingReservationsCommand(), context.CancellationToken);
        var expiredSubscriptions = await _sender.Send(new ExpirePendingSubscriptionsCommand(), context.CancellationToken);
        _logger.LogInformation(
            "Processed PaymentExpiredEvent ({PaymentId}); expired {Count} pending reservations and {SubCount} subscription items.",
            context.Message.PaymentId, expiredCount, expiredSubscriptions);
    }
}

