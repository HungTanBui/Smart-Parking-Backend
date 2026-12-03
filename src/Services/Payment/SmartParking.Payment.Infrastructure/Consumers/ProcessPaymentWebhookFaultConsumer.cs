using System.Text.Json;
using MassTransit;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Infrastructure.Consumers;

/// <summary>
/// MassTransit Fault consumer invoked when ProcessPaymentWebhookConsumer exhausts all 3 auto-retry attempts.
/// Transitions payment status to CANCELED instead of leaving it stuck in PENDING, per business requirements.
/// </summary>
public class ProcessPaymentWebhookFaultConsumer : IConsumer<Fault<ProcessPaymentWebhookMessage>>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ProcessPaymentWebhookFaultConsumer> _logger;

    public ProcessPaymentWebhookFaultConsumer(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        ILogger<ProcessPaymentWebhookFaultConsumer> logger)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<Fault<ProcessPaymentWebhookMessage>> context)
    {
        var originalMessage = context.Message.Message;
        var exceptions = context.Message.Exceptions;
        var exceptionMsg = exceptions.Length > 0 ? exceptions[0].Message : "Unknown network connection failure";

        _logger.LogError(
            "Webhook processing failed persistently after retry attempts for Gateway {Gateway}. Exception: {Error}",
            originalMessage.Gateway, exceptionMsg);

        PaymentTransaction? transaction = null;

        if (string.Equals(originalMessage.Gateway, "PayOs", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var payload = JsonSerializer.Deserialize<PayosWebhookPayload>(originalMessage.PayloadJson, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (payload?.Data != null)
                {
                    transaction = await _paymentRepository.GetByReferenceAsync(payload.Data.OrderCode.ToString(), context.CancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to parse PayOS payload in fault consumer.");
            }
        }
        else if (string.Equals(originalMessage.Gateway, "Vnpay", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var queryParams = JsonSerializer.Deserialize<Dictionary<string, string>>(originalMessage.PayloadJson, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (queryParams != null && queryParams.TryGetValue("vnp_TxnRef", out var txnRef))
                {
                    transaction = await _paymentRepository.GetByReferenceAsync(txnRef, context.CancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to parse VNPAY payload in fault consumer.");
            }
        }

        if (transaction != null && (transaction.Status == PaymentStatus.Pending || transaction.Status == PaymentStatus.Processing))
        {
            transaction.MarkAsCanceledDueToNetwork(3, exceptionMsg);
            _paymentRepository.Update(transaction);
            await _unitOfWork.SaveChangesAsync(context.CancellationToken);

            _logger.LogWarning(
                "Transaction {TxnRef} transitioned to CANCELED due to network timeout after 3 retries (not left as PENDING).",
                transaction.TransactionReference);

            await context.Publish(new PaymentCancelledEvent(
                PaymentId: transaction.Id,
                TransactionReference: transaction.TransactionReference,
                OrderReferenceId: transaction.OrderReferenceId,
                Reason: transaction.FailureReason ?? PaymentMessages.NetworkTimeoutAfterRetry,
                CancelledAtUtc: DateTime.UtcNow), context.CancellationToken);
        }
    }
}

