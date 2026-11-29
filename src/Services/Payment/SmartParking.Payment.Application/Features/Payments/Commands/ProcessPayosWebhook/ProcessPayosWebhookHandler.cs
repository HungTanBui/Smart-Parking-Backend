using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Commands.ProcessPayosWebhook;

/// <summary>
/// Handler for processing PayOS webhook requests with signature verification and idempotency protection.
/// </summary>
public class ProcessPayosWebhookHandler : IRequestHandler<ProcessPayosWebhookCommand, PayosWebhookResponseDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPayosService _payosService;
    private readonly IPaymentCompletionService _completionService;
    private readonly INotificationSender? _notificationSender;
    private readonly ILogger<ProcessPayosWebhookHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the ProcessPayosWebhookHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="payosService">The PayOS gateway service.</param>
    /// <param name="completionService">Shared completion logic (status, wallet credit, receipt).</param>
    /// <param name="logger">The logger.</param>
    /// <param name="notificationSender">Optional notification sender for post-completion alerts.</param>
    public ProcessPayosWebhookHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IPayosService payosService,
        IPaymentCompletionService completionService,
        ILogger<ProcessPayosWebhookHandler> logger,
        INotificationSender? notificationSender = null)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _payosService = payosService;
        _completionService = completionService;
        _logger = logger;
        _notificationSender = notificationSender;
    }

    /// <summary>
    /// Handles the PayOS webhook notification.
    /// </summary>
    /// <param name="request">The webhook command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Acknowledgement for PayOS.</returns>
    public async Task<PayosWebhookResponseDto> Handle(
        ProcessPayosWebhookCommand request,
        CancellationToken cancellationToken)
    {
        PayosWebhookData webhookData;
        try
        {
            webhookData = await _payosService.VerifyWebhookDataAsync(request.Payload, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "PayOS webhook signature verification failed.");
            throw new BadRequestException(PaymentMessages.PayosSignatureInvalid, ErrorCodes.PayosSignatureInvalid);
        }

        var orderCodeStr = webhookData.OrderCode.ToString();
        var transaction = await _paymentRepository.GetByReferenceAsync(orderCodeStr, cancellationToken);

        if (transaction == null)
        {
            _logger.LogInformation("PayOS webhook received for orderCode {OrderCode} which was not found in DB (could be a test/confirm ping).", webhookData.OrderCode);
            return new PayosWebhookResponseDto(true, "Webhook acknowledged.");
        }

        if (transaction.Status == PaymentStatus.Completed || transaction.Status == PaymentStatus.Failed)
        {
            _logger.LogInformation("PayOS order {OrderCode} is already in terminal state {Status}. Idempotent return.", webhookData.OrderCode, transaction.Status);
            return new PayosWebhookResponseDto(true, "Order already confirmed.");
        }

        if (transaction.Amount != webhookData.Amount)
        {
            _logger.LogWarning(
                "PayOS webhook amount mismatch for OrderCode {OrderCode}: Expected {Expected}, Received {Received}",
                webhookData.OrderCode, transaction.Amount, webhookData.Amount);
            throw new BadRequestException(PaymentMessages.PayosAmountMismatch, ErrorCodes.PayosAmountMismatch);
        }

        // Only data.code is covered by the PayOS signature; the outer code can be edited in transit.
        var isSuccess = string.Equals(webhookData.Code, "00", StringComparison.OrdinalIgnoreCase);

        if (isSuccess)
        {
            var completed = await _completionService.CompleteAsync(
                transaction,
                new PaymentCompletionDetails(
                    GatewayTransactionNo: webhookData.PaymentLinkId ?? webhookData.Reference,
                    BankCode: webhookData.AccountNumber,
                    BankTranNo: webhookData.Reference,
                    CardType: "VietQR",
                    ResponseCode: webhookData.Code ?? "00",
                    PayDate: DateTime.UtcNow,
                    TopupDescription: $"Nạp tiền từ ngân hàng qua chuyển khoản VietQR ({orderCodeStr})"),
                cancellationToken);

            if (completed)
            {
                await _notificationSender.SendSafeAsync(
                    PaymentNotifications.ForCompletedTransaction(transaction),
                    _logger,
                    cancellationToken);
            }

            _logger.LogInformation("PayOS payment succeeded for OrderCode {OrderCode}, Amount: {Amount}", webhookData.OrderCode, webhookData.Amount);
            return new PayosWebhookResponseDto(true, PaymentMessages.PayosWebhookSuccess);
        }

        transaction.MarkAsFailed(
            reason: webhookData.Desc ?? "Thanh toán thất bại từ PayOS",
            responseCode: webhookData.Code);

        _logger.LogWarning("PayOS payment failed for OrderCode {OrderCode}, Code: {Code}, Desc: {Desc}",
            webhookData.OrderCode, webhookData.Code, webhookData.Desc);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return new PayosWebhookResponseDto(true, PaymentMessages.PayosWebhookSuccess);
    }
}
