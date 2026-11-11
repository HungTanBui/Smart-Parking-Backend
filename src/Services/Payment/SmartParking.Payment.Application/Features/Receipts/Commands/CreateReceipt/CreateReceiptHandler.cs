using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;

/// <summary>
/// Handler for explicitly issuing a payment receipt.
/// Idempotent: returns existing receipt if already issued for the payment.
/// Automatically dispatches receipt email if recipient address is available.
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
    private readonly ILogger<CreateReceiptHandler> _logger;

    public CreateReceiptHandler(
        IPaymentRepository paymentRepository,
        IReceiptRepository receiptRepository,
        IInvoiceAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<CreateReceiptHandler> logger,
        IVatInvoiceEmailService? emailService = null,
        IReceiptHtmlRenderer? htmlRenderer = null,
        IUserContactGateway? userContactGateway = null)
    {
        _paymentRepository = paymentRepository;
        _receiptRepository = receiptRepository;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _emailService = emailService;
        _htmlRenderer = htmlRenderer;
        _userContactGateway = userContactGateway;
    }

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

        // Idempotency: Return existing receipt if already generated
        var existingReceipt = await _receiptRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        if (existingReceipt != null)
        {
            _logger.LogInformation("Receipt {ReceiptNumber} already issued for PaymentId {PaymentId}",
                existingReceipt.ReceiptNumber, request.PaymentId);
            return PaymentReceiptDto.FromEntity(existingReceipt, transaction.TransactionReference);
        }

        var now = DateTime.UtcNow;
        var seq = await _receiptRepository.GetNextSequenceForDateAsync(now, cancellationToken);
        var receiptNumber = $"REC{now:yyyyMMdd}{seq:00000}";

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
            notes: request.Notes ?? transaction.OrderInfo);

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

        // Dispatch receipt email asynchronously if recipient email is resolved
        if (_emailService != null && _htmlRenderer != null)
        {
            var recipientEmail = request.ActorEmail;
            if (string.IsNullOrWhiteSpace(recipientEmail) && transaction.UserId.HasValue && _userContactGateway != null)
            {
                try
                {
                    var contact = await _userContactGateway.GetUserContactAsync(transaction.UserId.Value, cancellationToken);
                    recipientEmail = contact?.Email;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to resolve user contact for PaymentId {PaymentId}", transaction.Id);
                }
            }

            if (!string.IsNullOrWhiteSpace(recipientEmail))
            {
                try
                {
                    var html = _htmlRenderer.RenderReceiptHtml(receipt, transaction);
                    await _emailService.SendReceiptEmailAsync(receipt, recipientEmail, html, cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to send receipt email for Receipt {ReceiptNumber} to {RecipientEmail}", receiptNumber, recipientEmail);
                }
            }
        }

        return PaymentReceiptDto.FromEntity(receipt, transaction.TransactionReference);
    }
}

