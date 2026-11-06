using System.Text.Json;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessPayosWebhook;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Infrastructure.Consumers;

/// <summary>
/// MassTransit consumer for resilient, asynchronous processing of payment gateway webhooks.
/// Configured with 3-attempt auto-retry policy for transient network and database faults.
/// </summary>
public class ProcessPaymentWebhookConsumer : IConsumer<ProcessPaymentWebhookMessage>
{
    private readonly ISender _sender;
    private readonly IPaymentRepository _paymentRepository;
    private readonly ILogger<ProcessPaymentWebhookConsumer> _logger;

    public ProcessPaymentWebhookConsumer(
        ISender sender,
        IPaymentRepository paymentRepository,
        ILogger<ProcessPaymentWebhookConsumer> logger)
    {
        _sender = sender;
        _paymentRepository = paymentRepository;
        _logger = logger;
    }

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

            if (payload.Data != null)
            {
                var transaction = await _paymentRepository.GetByReferenceAsync(payload.Data.OrderCode.ToString(), context.CancellationToken);
                if (transaction != null && (transaction.Status == PaymentStatus.Success || transaction.Status == PaymentStatus.Completed))
                {
                    await context.Publish(new PaymentSucceededEvent(
                        PaymentId: transaction.Id,
                        TransactionReference: transaction.TransactionReference,
                        OrderReferenceId: transaction.OrderReferenceId,
                        UserId: transaction.UserId,
                        Amount: transaction.Amount,
                        PaymentMethod: transaction.PaymentMethod.ToString(),
                        PaymentType: transaction.PaymentType.ToString(),
                        PaidAtUtc: transaction.PayDate ?? DateTime.UtcNow), context.CancellationToken);

                    _logger.LogInformation("Published PaymentSucceededEvent for OrderCode {OrderCode}", payload.Data.OrderCode);
                }
            }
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

            if (queryParams.TryGetValue("vnp_TxnRef", out var txnRef) && !string.IsNullOrWhiteSpace(txnRef))
            {
                var transaction = await _paymentRepository.GetByReferenceAsync(txnRef, context.CancellationToken);
                if (transaction != null && (transaction.Status == PaymentStatus.Success || transaction.Status == PaymentStatus.Completed))
                {
                    await context.Publish(new PaymentSucceededEvent(
                        PaymentId: transaction.Id,
                        TransactionReference: transaction.TransactionReference,
                        OrderReferenceId: transaction.OrderReferenceId,
                        UserId: transaction.UserId,
                        Amount: transaction.Amount,
                        PaymentMethod: transaction.PaymentMethod.ToString(),
                        PaymentType: transaction.PaymentType.ToString(),
                        PaidAtUtc: transaction.PayDate ?? DateTime.UtcNow), context.CancellationToken);

                    _logger.LogInformation("Published PaymentSucceededEvent for TxnRef {TxnRef}", txnRef);
                }
            }
        }
    }
}

