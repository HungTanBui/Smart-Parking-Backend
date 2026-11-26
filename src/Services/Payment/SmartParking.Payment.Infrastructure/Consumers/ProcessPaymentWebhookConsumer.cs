using System.Text.Json;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessPayosWebhook;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Infrastructure.Consumers;

/// <summary>
/// MassTransit consumer for resilient, asynchronous processing of payment gateway webhooks.
/// Configured with 3-attempt auto-retry policy for transient network and database faults.
/// </summary>
public class ProcessPaymentWebhookConsumer : IConsumer<ProcessPaymentWebhookMessage>
{
    private readonly ISender _sender;
    private readonly ILogger<ProcessPaymentWebhookConsumer> _logger;

    /// <summary>Creates the consumer.</summary>
    /// <param name="sender">MediatR sender that runs the gateway-specific webhook command.</param>
    /// <param name="logger">Logger for received and rejected webhooks.</param>
    public ProcessPaymentWebhookConsumer(
        ISender sender,
        ILogger<ProcessPaymentWebhookConsumer> logger)
    {
        _sender = sender;
        _logger = logger;
    }

    /// <summary>Forwards a queued PayOS or VNPay webhook to its MediatR command; other gateways are ignored.</summary>
    /// <param name="context">MassTransit context carrying the gateway name and the raw webhook payload.</param>
    /// <returns>A task that completes when the webhook command has run.</returns>
    public async Task Consume(ConsumeContext<ProcessPaymentWebhookMessage> context)
    {
        var message = context.Message;
        _logger.LogInformation("Consuming payment webhook from gateway {Gateway} received at {ReceivedAt}",
            message.Gateway, message.ReceivedAtUtc);

        if (string.Equals(message.Gateway, "PayOs", StringComparison.OrdinalIgnoreCase))
        {
            var payload = JsonSerializer.Deserialize<PayosWebhookPayload>(message.PayloadJson, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (payload == null)
            {
                _logger.LogWarning("Invalid PayOS webhook JSON payload format.");
                return;
            }

            var result = await _sender.Send(new ProcessPayosWebhookCommand(payload), context.CancellationToken);
            _logger.LogInformation("PayOS webhook command executed: {Success} - {Message}", result.Success, result.Message);
        }
        else if (string.Equals(message.Gateway, "Vnpay", StringComparison.OrdinalIgnoreCase))
        {
            var queryParams = JsonSerializer.Deserialize<Dictionary<string, string>>(message.PayloadJson, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (queryParams == null)
            {
                _logger.LogWarning("Invalid VNPAY IPN JSON query params format.");
                return;
            }

            var result = await _sender.Send(new ProcessVnpayIpnCommand(queryParams), context.CancellationToken);
            _logger.LogInformation("VNPAY IPN command executed: {RspCode} - {Message}", result.RspCode, result.Message);
        }
    }
}

