using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Publishes integration events for payment lifecycle changes without coupling Application to MassTransit.
/// </summary>
public interface IPaymentEventPublisher
{
    Task PublishPaymentSucceededAsync(PaymentSucceededEvent @event, CancellationToken cancellationToken = default);
}

