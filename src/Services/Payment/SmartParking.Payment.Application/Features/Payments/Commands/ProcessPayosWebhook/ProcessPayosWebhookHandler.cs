using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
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
    private readonly IWalletRepository? _walletRepository;
    private readonly ISender? _sender;

    /// <summary>
    /// Initializes a new instance of the ProcessPayosWebhookHandler.
    /// </summary>
    public ProcessPayosWebhookHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IPayosService payosService,
        ILogger<ProcessPayosWebhookHandler> logger,
        IWalletRepository? walletRepository = null,
        ISender? sender = null)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _payosService = payosService;
        _logger = logger;
        _walletRepository = walletRepository;
        _sender = sender;
    }

    /// <summary>
    /// Handles the PayOS webhook notification.
    /// </summary>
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

            // Nạp tiền vào ví nếu giao dịch có loại là WalletTopup
            if (transaction.PaymentType == PaymentType.WalletTopup && transaction.UserId.HasValue && _walletRepository != null)
            {
                var wallet = await _walletRepository.GetByUserIdAsync(transaction.UserId.Value, cancellationToken);
                if (wallet != null)
                {
                    var balanceBefore = wallet.Balance;
                    var topupDesc = $"Nạp tiền từ ngân hàng qua chuyển khoản VietQR ({orderCodeStr})";
                    wallet.Deposit(transaction.Amount, topupDesc);
                    await _walletRepository.UpdateAsync(wallet, cancellationToken);

                    var walletTx = WalletTransaction.CreateTopup(
                        walletId: wallet.Id,
                        userId: transaction.UserId.Value,
                        amount: transaction.Amount,
                        balanceBefore: balanceBefore,
                        description: topupDesc,
                        referenceId: orderCodeStr);

                    await _walletRepository.AddTransactionAsync(walletTx, cancellationToken);
                }
            }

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

        // Auto-issue receipt & dispatch email on successful PayOS payment
        if (_sender != null && isSuccess)
        {
            try
            {
                await _sender.Send(new CreateReceiptCommand(
                    PaymentId: transaction.Id,
                    PayerName: "Khách hàng",
                    ActorId: transaction.UserId,
                    ActorEmail: null), cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to auto-issue receipt on PayOS webhook for Payment {PaymentId}", transaction.Id);
            }
        }
        return new PayosWebhookResponseDto(true, PaymentMessages.PayosWebhookSuccess);
    }
}
