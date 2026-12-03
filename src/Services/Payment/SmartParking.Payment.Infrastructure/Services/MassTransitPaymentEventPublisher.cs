using MassTransit;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// MassTransit implementation of <see cref="IPaymentEventPublisher"/>.
/// </summary>
public sealed class MassTransitPaymentEventPublisher : IPaymentEventPublisher
{
    private readonly IPublishEndpoint _publishEndpoint;

    public MassTransitPaymentEventPublisher(IPublishEndpoint publishEndpoint)
    {
        _publishEndpoint = publishEndpoint;
    }

    public Task PublishPaymentSucceededAsync(PaymentSucceededEvent @event, CancellationToken cancellationToken = default)
        => _publishEndpoint.Publish(@event, cancellationToken);
}

