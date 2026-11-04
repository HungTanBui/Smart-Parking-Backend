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
    private readonly ILogger<ProcessPayosWebhookHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the ProcessPayosWebhookHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="payosService">The PayOS gateway service.</param>
    /// <param name="logger">The logger.</param>
    public ProcessPayosWebhookHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IPayosService payosService,
        ILogger<ProcessPayosWebhookHandler> logger)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _payosService = payosService;
        _logger = logger;
    }

    /// <summary>
    /// Handles the PayOS webhook notification.
    /// </summary>
    /// <param name="request">The webhook payload command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Acknowledgment response.</returns>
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
            // Support PayOS dashboard webhook endpoint verification/test pings where dummy orderCodes are sent
            _logger.LogInformation("PayOS webhook received for orderCode {OrderCode} which was not found in DB (could be a test/confirm ping).", webhookData.OrderCode);
            return new PayosWebhookResponseDto(true, "Webhook acknowledged.");
        }

        if (transaction.Status == PaymentStatus.Completed || transaction.Status == PaymentStatus.Failed)
        {
            _logger.LogInformation("PayOS order {OrderCode} is already in terminal state {Status}. Idempotent return.", webhookData.OrderCode, transaction.Status);
            return new PayosWebhookResponseDto(true, "Order already confirmed.");
        }

        if ((int)transaction.Amount != webhookData.Amount)
        {
            _logger.LogWarning(
                "PayOS webhook amount mismatch for OrderCode {OrderCode}: Expected {Expected}, Received {Received}",
                webhookData.OrderCode, transaction.Amount, webhookData.Amount);
            throw new BadRequestException(PaymentMessages.PayosAmountMismatch, ErrorCodes.PayosAmountMismatch);
        }

        var isSuccess = string.Equals(webhookData.Code, "00", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(request.Payload.Code, "00", StringComparison.OrdinalIgnoreCase);

        if (isSuccess)
        {
            transaction.MarkAsCompleted(
                vnpayTransactionNo: webhookData.PaymentLinkId ?? webhookData.Reference,
                bankCode: webhookData.AccountNumber,
                bankTranNo: webhookData.Reference,
                cardType: "VietQR",
                responseCode: webhookData.Code ?? "00",
                payDate: DateTime.UtcNow);

            _logger.LogInformation("PayOS payment succeeded for OrderCode {OrderCode}, Amount: {Amount}", webhookData.OrderCode, webhookData.Amount);
        }
        else
        {
            transaction.MarkAsFailed(
                reason: webhookData.Desc ?? "Thanh toán thất bại từ PayOS",
                responseCode: webhookData.Code);

            _logger.LogWarning("PayOS payment failed for OrderCode {OrderCode}, Code: {Code}, Desc: {Desc}",
                webhookData.OrderCode, webhookData.Code, webhookData.Desc);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return new PayosWebhookResponseDto(true, PaymentMessages.PayosWebhookSuccess);
    }
}

