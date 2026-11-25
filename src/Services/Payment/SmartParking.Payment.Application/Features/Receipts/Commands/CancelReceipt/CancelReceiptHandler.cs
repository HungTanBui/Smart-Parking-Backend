using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Receipts.Commands.CancelReceipt;

/// <summary>
/// Handler for cancelling an issued payment receipt.
/// </summary>
public class CancelReceiptHandler : IRequestHandler<CancelReceiptCommand, PaymentReceiptDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IReceiptRepository _receiptRepository;
    private readonly IInvoiceAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<CancelReceiptHandler> _logger;

    public CancelReceiptHandler(
        IPaymentRepository paymentRepository,
        IReceiptRepository receiptRepository,
        IInvoiceAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<CancelReceiptHandler> logger)
    {
        _paymentRepository = paymentRepository;
        _receiptRepository = receiptRepository;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<PaymentReceiptDto> Handle(CancelReceiptCommand request, CancellationToken cancellationToken)
    {
        var transaction = await _paymentRepository.GetByIdAsync(request.PaymentId, cancellationToken);
        if (transaction == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound, ErrorCodes.PaymentNotFound);
        }

        var receipt = await _receiptRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        if (receipt == null)
        {
            throw new NotFoundException(PaymentMessages.ReceiptNotFound, ErrorCodes.ReceiptNotFound);
        }

        if (receipt.Status == ReceiptStatus.Cancelled)
        {
            throw new BadRequestException(PaymentMessages.ReceiptAlreadyCancelled, ErrorCodes.ReceiptAlreadyCancelled);
        }

        receipt.Cancel(request.CancellationReason);
        _receiptRepository.Update(receipt);

        var auditLog = InvoiceAuditLog.Record(
            action: InvoiceAuditAction.CancelReceipt,
            invoiceId: null,
            paymentId: transaction.Id,
            actorId: request.ActorId ?? transaction.UserId,
            actorEmail: request.ActorEmail,
            ipAddress: request.IpAddress,
            userAgent: request.UserAgent,
            details: $"Cancelled receipt {receipt.ReceiptNumber}. Reason: {request.CancellationReason}");

        await _auditLogRepository.AddAsync(auditLog, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Cancelled receipt {ReceiptNumber} for PaymentId {PaymentId}", receipt.ReceiptNumber, request.PaymentId);
        return PaymentReceiptDto.FromEntity(receipt, transaction.TransactionReference);
    }
}

