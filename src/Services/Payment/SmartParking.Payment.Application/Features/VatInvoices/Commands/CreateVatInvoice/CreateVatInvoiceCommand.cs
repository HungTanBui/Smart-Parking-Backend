using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;

/// <summary>
/// Command to request and issue an electronic VAT invoice (Corporate or Individual) for a completed service payment.
/// </summary>
/// <param name="PaymentId">Target payment transaction ID.</param>
/// <param name="BuyerCompanyName">Legal company name (required for <see cref="InvoiceType.Corporate"/>).</param>
/// <param name="BuyerTaxCode">Buyer tax code MST (required for <see cref="InvoiceType.Corporate"/>).</param>
/// <param name="BuyerAddress">Registered business address (required for <see cref="InvoiceType.Corporate"/>).</param>
/// <param name="BuyerEmail">Recipient email address.</param>
/// <param name="BuyerName">Optional buyer or representative name.</param>
/// <param name="InvoiceType">Classification type (<see cref="InvoiceType.Corporate"/> or <see cref="InvoiceType.Individual"/>).</param>
/// <param name="BuyerPhone">Buyer phone number (required for <see cref="InvoiceType.Individual"/>).</param>
/// <param name="BuyerCitizenId">Optional 12-digit Vietnamese citizen ID (CCCD) for expense reimbursement.</param>
/// <param name="ActorId">Authenticated actor ID.</param>
/// <param name="ActorEmail">Authenticated actor email/username.</param>
/// <param name="IpAddress">Caller IP address for audit trail.</param>
/// <param name="UserAgent">Caller User-Agent for audit trail.</param>
public record CreateVatInvoiceCommand(
    Guid PaymentId,
    string? BuyerCompanyName = null,
    string? BuyerTaxCode = null,
    string? BuyerAddress = null,
    string BuyerEmail = "",
    string? BuyerName = null,
    InvoiceType InvoiceType = InvoiceType.Corporate,
    string? BuyerPhone = null,
    string? BuyerCitizenId = null,
    Guid? ActorId = null,
    string? ActorEmail = null,
    string? IpAddress = null,
    string? UserAgent = null) : IRequest<VatInvoiceDto>;
