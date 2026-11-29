using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.VatInvoices.Commands.ResendVatInvoiceEmail;

/// <summary>
/// Handler that re-renders and resends an existing electronic VAT invoice email with cooldown protection and audit logging.
/// </summary>
public sealed class ResendVatInvoiceEmailHandler : IRequestHandler<ResendVatInvoiceEmailCommand, VatInvoiceDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IVatInvoiceRepository _vatInvoiceRepository;
    private readonly IInvoiceAuditLogRepository _auditLogRepository;
    private readonly IVatInvoiceHtmlRenderer _htmlRenderer;
    private readonly IVatInvoiceEmailService _emailService;
    private readonly IVatInvoiceResendLimiter _resendLimiter;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ResendVatInvoiceEmailHandler> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="ResendVatInvoiceEmailHandler"/>.
    /// </summary>
    /// <param name="paymentRepository">Payment repository.</param>
    /// <param name="vatInvoiceRepository">VAT invoice repository.</param>
    /// <param name="auditLogRepository">Invoice audit log repository.</param>
    /// <param name="htmlRenderer">VAT invoice HTML renderer.</param>
    /// <param name="emailService">VAT invoice email service.</param>
    /// <param name="resendLimiter">Per-payment resend cooldown limiter.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger instance.</param>
    public ResendVatInvoiceEmailHandler(
        IPaymentRepository paymentRepository,
        IVatInvoiceRepository vatInvoiceRepository,
        IInvoiceAuditLogRepository auditLogRepository,
        IVatInvoiceHtmlRenderer htmlRenderer,
        IVatInvoiceEmailService emailService,
        IVatInvoiceResendLimiter resendLimiter,
        IUnitOfWork unitOfWork,
        ILogger<ResendVatInvoiceEmailHandler> logger)
    {
        _paymentRepository = paymentRepository;
        _vatInvoiceRepository = vatInvoiceRepository;
        _auditLogRepository = auditLogRepository;
        _htmlRenderer = htmlRenderer;
        _emailService = emailService;
        _resendLimiter = resendLimiter;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    /// <summary>
    /// Validates payment and invoice existence, enforces the resend cooldown, resends the VAT invoice email,
    /// and persists an immutable audit log entry.
    /// </summary>
    /// <param name="request">Resend VAT invoice email command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The existing VAT invoice DTO.</returns>
    public async Task<VatInvoiceDto> Handle(ResendVatInvoiceEmailCommand request, CancellationToken cancellationToken)
    {
        var transaction = await _paymentRepository.GetByIdAsync(request.PaymentId, cancellationToken)
            ?? throw new NotFoundException(PaymentMessages.PaymentNotFound, ErrorCodes.CODE_PAYMENT_NOT_FOUND);

        var invoice = await _vatInvoiceRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken)
            ?? throw new NotFoundException(PaymentMessages.VatInvoiceNotFound, ErrorCodes.CODE_VAT_INVOICE_NOT_FOUND);

        var (allowed, retryAfterSeconds) = _resendLimiter.TryAcquire(request.PaymentId);
        if (!allowed)
        {
            throw new BadRequestException(
                string.Format(PaymentMessages.VatInvoiceResendCooldownFormat, retryAfterSeconds),
                ErrorCodes.CODE_VAT_INVOICE_RESEND_COOLDOWN);
        }

        var html = _htmlRenderer.RenderVatInvoiceHtml(invoice, transaction);
        await _emailService.SendVatInvoiceEmailAsync(invoice, html, cancellationToken);

        var auditLog = InvoiceAuditLog.Record(
            action: InvoiceAuditAction.ResendEmail,
            invoiceId: invoice.Id,
            paymentId: transaction.Id,
            actorId: request.ActorId ?? transaction.UserId,
            actorEmail: request.ActorEmail,
            ipAddress: request.IpAddress,
            userAgent: request.UserAgent,
            details: $"Resent VAT invoice {invoice.InvoiceNumber} (Serial: {invoice.InvoiceSerial}) email.");

        await _auditLogRepository.AddAsync(auditLog, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Resent VAT invoice {InvoiceNumber} email for PaymentId {PaymentId}.",
            invoice.InvoiceNumber,
            transaction.Id);

        return VatInvoiceDto.FromEntity(invoice);
    }
}
