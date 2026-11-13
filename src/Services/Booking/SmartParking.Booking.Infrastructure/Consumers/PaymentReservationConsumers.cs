using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.ExpirePendingReservations;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Booking.Infrastructure.Consumers;

/// <summary>
/// Consumes <see cref="PaymentSucceededEvent"/> and idempotently confirms matching pending reservations.
/// </summary>
public sealed class PaymentSucceededReservationConsumer : IConsumer<PaymentSucceededEvent>
{
    private readonly ISender _sender;
    private readonly ILogger<PaymentSucceededReservationConsumer> _logger;

    public PaymentSucceededReservationConsumer(
        ISender sender,
        ILogger<PaymentSucceededReservationConsumer> logger)
    {
        _sender = sender;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<PaymentSucceededEvent> context)
    {
        var message = context.Message;
        if (!Guid.TryParse(message.OrderReferenceId, out var reservationId))
        {
            return;
        }

        try
        {
            await _sender.Send(new ConfirmReservationCommand(reservationId, message.Amount), context.CancellationToken);
            _logger.LogInformation(
                "Confirmed reservation {ReservationId} via PaymentSucceededEvent ({PaymentId})",
                reservationId, message.PaymentId);
        }
        catch (NotFoundException)
        {
            // OrderReferenceId may belong to another domain (e.g. session fee or top-up)
        }
        catch (BusinessRuleException ex)
        {
            // Idempotent when already confirmed via synchronous gRPC or already expired
            _logger.LogInformation(
                "Skipped PaymentSucceededEvent for reservation {ReservationId}: {Reason}",
                reservationId, ex.Message);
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

