using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Settings;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Common;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;

/// <summary>
/// Handler for creating, classifying (Corporate vs Individual), issuing, and dispatching an electronic VAT Invoice
/// with server-enforced 10% VAT.
/// </summary>
public class CreateVatInvoiceHandler : IRequestHandler<CreateVatInvoiceCommand, VatInvoiceDto>
{
    private readonly ISender _sender;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IReceiptRepository _receiptRepository;
    private readonly IVatInvoiceRepository _vatInvoiceRepository;
    private readonly IInvoiceAuditLogRepository _auditLogRepository;
    private readonly INumberToWordsConverter _numberToWordsConverter;
    private readonly IVatInvoiceHtmlRenderer _htmlRenderer;
    private readonly IVatInvoiceEmailService _emailService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly VatInvoiceSettings _settings;
    private readonly ILogger<CreateVatInvoiceHandler> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="CreateVatInvoiceHandler"/>.
    /// </summary>
    public CreateVatInvoiceHandler(
        ISender sender,
        IPaymentRepository paymentRepository,
        IReceiptRepository receiptRepository,
        IVatInvoiceRepository vatInvoiceRepository,
        IInvoiceAuditLogRepository auditLogRepository,
        INumberToWordsConverter numberToWordsConverter,
        IVatInvoiceHtmlRenderer htmlRenderer,
        IVatInvoiceEmailService emailService,
        IUnitOfWork unitOfWork,
        ILogger<CreateVatInvoiceHandler> logger,
        VatInvoiceSettings? settings = null)
    {
        _sender = sender;
        _paymentRepository = paymentRepository;
        _receiptRepository = receiptRepository;
        _vatInvoiceRepository = vatInvoiceRepository;
        _auditLogRepository = auditLogRepository;
        _numberToWordsConverter = numberToWordsConverter;
        _htmlRenderer = htmlRenderer;
        _emailService = emailService;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _settings = settings ?? new VatInvoiceSettings();
    }

    /// <summary>
    /// Validates eligibility, enforces classification &amp; 10% VAT rules, issues a new VAT invoice (or handles idempotent retry),
    /// records a PII-masked audit log, and dispatches the electronic invoice email.
    /// </summary>
    /// <param name="request">VAT invoice creation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Issued or existing VAT invoice DTO.</returns>
    public async Task<VatInvoiceDto> Handle(CreateVatInvoiceCommand request, CancellationToken cancellationToken)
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

        if (transaction.PaymentType == PaymentType.WalletTopup)
        {
            throw new BadRequestException(PaymentMessages.VatNotApplicableForTopup, ErrorCodes.CODE_VAT_NOT_APPLICABLE_FOR_TOPUP);
        }

        // Idempotency: Return existing invoice if same classification, or reject with 409 Conflict if classification differs.
        var existingInvoice = await _vatInvoiceRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        if (existingInvoice != null)
        {
            if (existingInvoice.InvoiceType != request.InvoiceType)
            {
                throw new ConflictException(PaymentMessages.VatInvoiceTypeConflict, ErrorCodes.CODE_VAT_INVOICE_TYPE_CONFLICT);
            }

            _logger.LogInformation(
                "VAT Invoice already issued for PaymentId {PaymentId}, returning existing invoice {InvoiceNumber} and re-dispatching email to {BuyerEmail}",
                request.PaymentId, existingInvoice.InvoiceNumber, existingInvoice.BuyerEmail);

            try
            {
                var html = _htmlRenderer.RenderVatInvoiceHtml(existingInvoice, transaction);
                await _emailService.SendVatInvoiceEmailAsync(existingInvoice, html, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to re-send VAT invoice email for Invoice {InvoiceNumber} to {BuyerEmail}",
                    existingInvoice.InvoiceNumber, existingInvoice.BuyerEmail);
            }

            return VatInvoiceDto.FromEntity(existingInvoice);
        }

        var receipt = await _receiptRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        if (receipt == null)
        {
            await _sender.Send(new CreateReceiptCommand(
                PaymentId: transaction.Id,
                PayerName: request.BuyerName ?? request.BuyerCompanyName ?? "Khách lẻ",
                ActorId: request.ActorId ?? transaction.UserId,
                ActorEmail: !string.IsNullOrWhiteSpace(request.BuyerEmail) ? request.BuyerEmail.Trim() : request.ActorEmail,
                IpAddress: request.IpAddress,
                UserAgent: request.UserAgent), cancellationToken);

            receipt = await _receiptRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        }

        var vatRate = _settings.DefaultVatRate > 0m ? _settings.DefaultVatRate : VatCalculator.StandardVatRate;
        var seqInvoice = await _vatInvoiceRepository.GetNextInvoiceNumberSequenceAsync(cancellationToken);
        var invoiceNumber = seqInvoice.ToString("D7");
        var invoiceSerial = request.InvoiceType == InvoiceType.Individual
            ? _settings.IndividualSerial
            : _settings.DefaultSerial;

        var normalizedPhone = string.IsNullOrWhiteSpace(request.BuyerPhone)
            ? null
            : request.BuyerPhone.Replace(" ", "").Replace("-", "").Trim();

        var words = _numberToWordsConverter.ConvertToVietnameseWords(transaction.Amount);

        var invoice = VatInvoice.Create(
            invoiceNumber: invoiceNumber,
            invoiceSerial: invoiceSerial,
            paymentId: transaction.Id,
            receiptId: receipt?.Id,
            userId: request.ActorId ?? transaction.UserId,
            sellerName: _settings.SellerName,
            sellerTaxCode: _settings.SellerTaxCode,
            sellerAddress: _settings.SellerAddress,
            sellerPhone: _settings.SellerPhone,
            buyerCompanyName: request.BuyerCompanyName,
            buyerTaxCode: request.BuyerTaxCode,
            buyerAddress: request.BuyerAddress,
            buyerEmail: request.BuyerEmail,
            buyerName: request.BuyerName,
            totalAmount: transaction.Amount,
            vatRate: vatRate,
            amountInWords: words,
            invoiceType: request.InvoiceType,
            buyerPhone: normalizedPhone,
            buyerCitizenId: request.BuyerCitizenId);

        await _vatInvoiceRepository.AddAsync(invoice, cancellationToken);

        var auditDetails = BuildAuditDetails(invoice);
        var auditLog = InvoiceAuditLog.Record(
            action: InvoiceAuditAction.IssueVatInvoice,
            invoiceId: invoice.Id,
            paymentId: transaction.Id,
            actorId: request.ActorId ?? transaction.UserId,
            actorEmail: request.ActorEmail ?? request.BuyerEmail,
            ipAddress: request.IpAddress,
            userAgent: request.UserAgent,
            details: auditDetails);

        await _auditLogRepository.AddAsync(auditLog, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Successfully issued {InvoiceType} VAT Invoice {InvoiceNumber} for PaymentId {PaymentId}",
            invoice.InvoiceType, invoiceNumber, transaction.Id);

        try
        {
            var html = _htmlRenderer.RenderVatInvoiceHtml(invoice, transaction);
            await _emailService.SendVatInvoiceEmailAsync(invoice, html, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send VAT invoice email for Invoice {InvoiceNumber} to {BuyerEmail}",
                invoiceNumber, invoice.BuyerEmail);
        }

        return VatInvoiceDto.FromEntity(invoice);
    }

    private static string BuildAuditDetails(VatInvoice invoice)
    {
        if (invoice.InvoiceType == InvoiceType.Individual)
        {
            var maskedCccd = PiiMasker.MaskCitizenId(invoice.BuyerCitizenId);
            var cccdNote = maskedCccd != null ? $", CCCD: {maskedCccd}" : string.Empty;
            return $"Issued Individual VAT invoice {invoice.InvoiceNumber} (Serial: {invoice.InvoiceSerial}) for Buyer Phone: {invoice.BuyerPhone}{cccdNote}";
        }

        return $"Issued Corporate VAT invoice {invoice.InvoiceNumber} (Serial: {invoice.InvoiceSerial}) for Buyer: {invoice.BuyerCompanyName} (TaxCode: {invoice.BuyerTaxCode})";
    }
}
