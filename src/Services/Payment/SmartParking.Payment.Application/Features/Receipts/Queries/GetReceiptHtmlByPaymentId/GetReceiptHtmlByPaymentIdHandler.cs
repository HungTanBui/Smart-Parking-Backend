using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptHtmlByPaymentId;

/// <summary>
/// Handler for rendering receipt HTML and logging the audit trail.
/// </summary>
public class GetReceiptHtmlByPaymentIdHandler : IRequestHandler<GetReceiptHtmlByPaymentIdQuery, string>
{
    private readonly ISender _sender;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IReceiptRepository _receiptRepository;
    private readonly IReceiptHtmlRenderer _htmlRenderer;
    private readonly IInvoiceAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<GetReceiptHtmlByPaymentIdHandler> _logger;

    public GetReceiptHtmlByPaymentIdHandler(
        ISender sender,
        IPaymentRepository paymentRepository,
        IReceiptRepository receiptRepository,
        IReceiptHtmlRenderer htmlRenderer,
        IInvoiceAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<GetReceiptHtmlByPaymentIdHandler> logger)
    {
        _sender = sender;
        _paymentRepository = paymentRepository;
        _receiptRepository = receiptRepository;
        _htmlRenderer = htmlRenderer;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<string> Handle(GetReceiptHtmlByPaymentIdQuery request, CancellationToken cancellationToken)
    {
        var transaction = await _paymentRepository.GetByIdAsync(request.PaymentId, cancellationToken);
        if (transaction == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound, ErrorCodes.PaymentNotFound);
        }

        var receipt = await _receiptRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        if (receipt == null)
        {
            // Auto-issue receipt via explicit Command
            await _sender.Send(new CreateReceiptCommand(
                PaymentId: request.PaymentId,
                ActorId: request.ActorId,
                ActorEmail: request.ActorEmail,
                IpAddress: request.IpAddress,
                UserAgent: request.UserAgent), cancellationToken);

            receipt = await _receiptRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        }

        if (receipt == null)
        {
            throw new NotFoundException(PaymentMessages.ReceiptNotFound, ErrorCodes.ReceiptNotFound);
        }

        var html = _htmlRenderer.RenderReceiptHtml(receipt, transaction);

        // Record audit view log
        var auditLog = InvoiceAuditLog.Record(
            action: InvoiceAuditAction.ViewReceiptHtml,
            invoiceId: null,
            paymentId: transaction.Id,
            actorId: request.ActorId ?? transaction.UserId,
            actorEmail: request.ActorEmail,
            ipAddress: request.IpAddress,
            userAgent: request.UserAgent,
            details: $"Viewed HTML receipt {receipt.ReceiptNumber}");

        await _auditLogRepository.AddAsync(auditLog, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Rendered HTML for receipt {ReceiptNumber}", receipt.ReceiptNumber);
        return html;
    }
}
