using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceHtmlByPaymentId;

/// <summary>
/// Handler for rendering VAT invoice HTML and logging audit trail.
/// </summary>
public class GetVatInvoiceHtmlByPaymentIdHandler : IRequestHandler<GetVatInvoiceHtmlByPaymentIdQuery, string>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IVatInvoiceRepository _vatInvoiceRepository;
    private readonly IVatInvoiceHtmlRenderer _htmlRenderer;
    private readonly IInvoiceAuditLogRepository _auditLogRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<GetVatInvoiceHtmlByPaymentIdHandler> _logger;

    public GetVatInvoiceHtmlByPaymentIdHandler(
        IPaymentRepository paymentRepository,
        IVatInvoiceRepository vatInvoiceRepository,
        IVatInvoiceHtmlRenderer htmlRenderer,
        IInvoiceAuditLogRepository auditLogRepository,
        IUnitOfWork unitOfWork,
        ILogger<GetVatInvoiceHtmlByPaymentIdHandler> logger)
    {
        _paymentRepository = paymentRepository;
        _vatInvoiceRepository = vatInvoiceRepository;
        _htmlRenderer = htmlRenderer;
        _auditLogRepository = auditLogRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<string> Handle(GetVatInvoiceHtmlByPaymentIdQuery request, CancellationToken cancellationToken)
    {
        var invoice = await _vatInvoiceRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        if (invoice == null)
        {
            throw new NotFoundException(PaymentMessages.VatInvoiceNotFound, ErrorCodes.VatInvoiceNotFound);
        }

        var transaction = await _paymentRepository.GetByIdAsync(request.PaymentId, cancellationToken);
        if (transaction == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound, ErrorCodes.PaymentNotFound);
        }

        var html = _htmlRenderer.RenderVatInvoiceHtml(invoice, transaction);

        // Record audit view log
        var auditLog = InvoiceAuditLog.Record(
            action: InvoiceAuditAction.ViewInvoiceHtml,
            invoiceId: invoice.Id,
            paymentId: invoice.PaymentId,
            actorId: request.ActorId ?? invoice.UserId,
            actorEmail: request.ActorEmail,
            ipAddress: request.IpAddress,
            userAgent: request.UserAgent,
            details: $"Viewed HTML VAT invoice {invoice.InvoiceNumber} (Serial: {invoice.InvoiceSerial})");

        await _auditLogRepository.AddAsync(auditLog, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Rendered HTML for VAT invoice {InvoiceNumber}", invoice.InvoiceNumber);
        return html;
    }
}

