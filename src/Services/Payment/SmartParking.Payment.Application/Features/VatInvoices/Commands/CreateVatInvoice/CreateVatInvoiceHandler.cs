using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;

/// <summary>
/// Handler for creating, issuing, and dispatching an electronic VAT Invoice.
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
    private readonly ILogger<CreateVatInvoiceHandler> _logger;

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
        ILogger<CreateVatInvoiceHandler> logger)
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
    }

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

        // Idempotency: Return existing invoice if already issued, but re-dispatch email on retry
        var existingInvoice = await _vatInvoiceRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        if (existingInvoice != null)
        {
            _logger.LogInformation("VAT Invoice already issued for PaymentId {PaymentId}, returning existing invoice {InvoiceNumber} and re-dispatching email to {BuyerEmail}",
                request.PaymentId, existingInvoice.InvoiceNumber, request.BuyerEmail);

            try
            {
                var html = _htmlRenderer.RenderVatInvoiceHtml(existingInvoice, transaction);
                await _emailService.SendVatInvoiceEmailAsync(existingInvoice, html, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to re-send VAT invoice email for Invoice {InvoiceNumber} to {BuyerEmail}", existingInvoice.InvoiceNumber, request.BuyerEmail);
            }

            return VatInvoiceDto.FromEntity(existingInvoice);
        }

        // Ensure receipt exists via explicit Command
        var receipt = await _receiptRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        if (receipt == null)
        {
            await _sender.Send(new CreateReceiptCommand(
                PaymentId: transaction.Id,
                PayerName: request.BuyerName ?? request.BuyerCompanyName,
                ActorId: request.ActorId ?? transaction.UserId,
                ActorEmail: request.ActorEmail ?? request.BuyerEmail,
                IpAddress: request.IpAddress,
                UserAgent: request.UserAgent), cancellationToken);

            receipt = await _receiptRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        }

        var vatRate = request.VatRate ?? 0.08m; // Default 8% VAT
        var seqInvoice = await _vatInvoiceRepository.GetNextInvoiceNumberSequenceAsync(cancellationToken);
        var invoiceNumber = seqInvoice.ToString("D7");
        var invoiceSerial = "1C26TMM";

        var words = _numberToWordsConverter.ConvertToVietnameseWords(transaction.Amount);

        var invoice = VatInvoice.Create(
            invoiceNumber: invoiceNumber,
            invoiceSerial: invoiceSerial,
            paymentId: transaction.Id,
            receiptId: receipt?.Id,
            userId: request.ActorId ?? transaction.UserId,
            sellerName: "CÔNG TY CỔ PHẦN SMART PARKING VIỆT NAM",
            sellerTaxCode: "0318999888",
            sellerAddress: "Khu Công Nghệ Cao, TP. Thủ Đức, TP. Hồ Chí Minh",
            sellerPhone: "1900 8888",
            buyerCompanyName: request.BuyerCompanyName,
            buyerTaxCode: request.BuyerTaxCode,
            buyerAddress: request.BuyerAddress,
            buyerEmail: request.BuyerEmail,
            buyerName: request.BuyerName,
            totalAmount: transaction.Amount,
            vatRate: vatRate,
            amountInWords: words);

        await _vatInvoiceRepository.AddAsync(invoice, cancellationToken);

        // Record audit trail
        var auditLog = InvoiceAuditLog.Record(
            action: InvoiceAuditAction.IssueVatInvoice,
            invoiceId: invoice.Id,
            paymentId: transaction.Id,
            actorId: request.ActorId ?? transaction.UserId,
            actorEmail: request.ActorEmail ?? request.BuyerEmail,
            ipAddress: request.IpAddress,
            userAgent: request.UserAgent,
            details: $"Issued VAT invoice {invoiceNumber} (Serial: {invoiceSerial}) for Buyer: {request.BuyerCompanyName} (TaxCode: {request.BuyerTaxCode})");

        await _auditLogRepository.AddAsync(auditLog, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Successfully issued VAT Invoice {InvoiceNumber} for PaymentId {PaymentId}", invoiceNumber, transaction.Id);

        // Dispatch Email asynchronously with error containment
        try
        {
            var html = _htmlRenderer.RenderVatInvoiceHtml(invoice, transaction);
            await _emailService.SendVatInvoiceEmailAsync(invoice, html, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send VAT invoice email for Invoice {InvoiceNumber} to {BuyerEmail}", invoiceNumber, request.BuyerEmail);
        }

        return VatInvoiceDto.FromEntity(invoice);
    }
}

