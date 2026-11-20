using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Settings;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Common;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;

/// <summary>
/// Handler for explicitly issuing a payment receipt.
/// Idempotent: returns existing receipt if already issued for the payment.
/// Service payments include 10% VAT and email delivery; wallet top-ups carry 0% VAT and skip email delivery.
/// </summary>
public class CreateReceiptHandler : IRequestHandler<CreateReceiptCommand, PaymentReceiptDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IReceiptRepository _receiptRepository;
    private readonly IInvoiceAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IVatInvoiceEmailService? _emailService;
    private readonly IReceiptHtmlRenderer? _htmlRenderer;
    private readonly IUserContactGateway? _userContactGateway;
    private readonly VatInvoiceSettings _settings;
    private readonly ILogger<CreateReceiptHandler> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="CreateReceiptHandler"/>.
    /// </summary>
    public CreateReceiptHandler(
        IPaymentRepository paymentRepository,
        IReceiptRepository receiptRepository,
        IInvoiceAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<CreateReceiptHandler> logger,
        IVatInvoiceEmailService? emailService = null,
        IReceiptHtmlRenderer? htmlRenderer = null,
        IUserContactGateway? userContactGateway = null,
        VatInvoiceSettings? settings = null)
    {
        _paymentRepository = paymentRepository;
        _receiptRepository = receiptRepository;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _emailService = emailService;
        _htmlRenderer = htmlRenderer;
        _userContactGateway = userContactGateway;
        _settings = settings ?? new VatInvoiceSettings();
    }

    /// <summary>
    /// Issues a payment receipt idempotently and dispatches a receipt email for service payments (never for wallet top-ups).
    /// </summary>
    /// <param name="request">Receipt issuance command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Issued or existing receipt DTO.</returns>
    public async Task<PaymentReceiptDto> Handle(CreateReceiptCommand request, CancellationToken cancellationToken)
    {
        var transaction = await _paymentRepository.GetByIdAsync(request.PaymentId, cancellationToken);
        if (transaction == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound, ErrorCodes.PaymentNotFound);
        }

        if (transaction.Status != PaymentStatus.Completed && transaction.Status != PaymentStatus.Success)
        {
            throw new BadRequestException(PaymentMessages.PaymentNotCompleted, ErrorCodes.PaymentNotCompleted);
        }

        // Idempotency: Return existing receipt if already generated, and ensure service payment email delivery.
        var existingReceipt = await _receiptRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        if (existingReceipt != null)
        {
            _logger.LogInformation("Receipt {ReceiptNumber} already issued for PaymentId {PaymentId}",
                existingReceipt.ReceiptNumber, request.PaymentId);
            if (existingReceipt.Status == ReceiptStatus.Issued)
            {
                await TrySendReceiptEmailAsync(existingReceipt, transaction, request.ActorEmail, cancellationToken);
            }
            return PaymentReceiptDto.FromEntity(existingReceipt, transaction.TransactionReference);
        }

        var now = DateTime.UtcNow;
        var seq = await _receiptRepository.GetNextSequenceForDateAsync(now, cancellationToken);
        var receiptNumber = $"REC{now:yyyyMMdd}{seq:00000}";

        var effectiveRate = transaction.PaymentType == PaymentType.WalletTopup
            ? 0m
            : (_settings.DefaultVatRate > 0m ? _settings.DefaultVatRate : VatCalculator.StandardVatRate);

        var receipt = PaymentReceipt.Create(
            receiptNumber: receiptNumber,
            paymentId: transaction.Id,
            orderReferenceId: transaction.OrderReferenceId,
            userId: transaction.UserId,
            payerName: request.PayerName,
            licensePlate: request.LicensePlate,
            amount: transaction.Amount,
            paymentMethod: transaction.PaymentMethod,
            paymentType: transaction.PaymentType,
            parkingLotName: request.ParkingLotName,
            notes: request.Notes ?? transaction.OrderInfo,
            vatRate: effectiveRate);

        await _receiptRepository.AddAsync(receipt, cancellationToken);

        var auditLog = InvoiceAuditLog.Record(
            action: InvoiceAuditAction.CreateReceipt,
            invoiceId: null,
            paymentId: transaction.Id,
            actorId: request.ActorId ?? transaction.UserId,
            actorEmail: request.ActorEmail,
            ipAddress: request.IpAddress,
            userAgent: request.UserAgent,
            details: $"Created receipt {receiptNumber} for payment {transaction.TransactionReference}");

        await _auditLogRepository.AddAsync(auditLog, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Generated PaymentReceipt {ReceiptNumber} for Payment {PaymentId}", receiptNumber, transaction.Id);

        // Wallet top-ups do not carry VAT and must not trigger receipt/invoice emails.
        if (transaction.PaymentType == PaymentType.WalletTopup)
        {
            _logger.LogInformation("Skipping receipt email delivery for WalletTopup PaymentId {PaymentId}", transaction.Id);
            return PaymentReceiptDto.FromEntity(receipt, transaction.TransactionReference);
        }

        await TrySendReceiptEmailAsync(receipt, transaction, request.ActorEmail, cancellationToken);

        return PaymentReceiptDto.FromEntity(receipt, transaction.TransactionReference);
    }

    /// <summary>
    /// Resolves a valid recipient email address (preferring a valid email input, then falling back to Identity gRPC)
    /// and dispatches the payment receipt email for non-topup service payments.
    /// </summary>
    /// <param name="receipt">The issued payment receipt.</param>
    /// <param name="transaction">The associated payment transaction.</param>
    /// <param name="requestedEmail">Optional email supplied on the command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task TrySendReceiptEmailAsync(
        PaymentReceipt receipt,
        PaymentTransaction transaction,
        string? requestedEmail,
        CancellationToken cancellationToken)
    {
        if (transaction.PaymentType == PaymentType.WalletTopup || _emailService == null || _htmlRenderer == null)
        {
            return;
        }

        var recipientEmail = !string.IsNullOrWhiteSpace(requestedEmail) && requestedEmail.Contains('@')
            ? requestedEmail.Trim()
            : null;

        if (string.IsNullOrWhiteSpace(recipientEmail) && transaction.UserId.HasValue && _userContactGateway != null)
        {
            try
            {
                var contact = await _userContactGateway.GetUserContactAsync(transaction.UserId.Value, cancellationToken);
                if (!string.IsNullOrWhiteSpace(contact?.Email) && contact.Email.Contains('@'))
                {
                    recipientEmail = contact.Email.Trim();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to resolve user contact for PaymentId {PaymentId}", transaction.Id);
            }
        }

        if (string.IsNullOrWhiteSpace(recipientEmail))
        {
            return;
        }

        try
        {
            var html = _htmlRenderer.RenderReceiptHtml(receipt, transaction);
            await _emailService.SendReceiptEmailAsync(receipt, recipientEmail, html, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send receipt email for Receipt {ReceiptNumber} to {RecipientEmail}",
                receipt.ReceiptNumber, recipientEmail);
        }
    }
}
