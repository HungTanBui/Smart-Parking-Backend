using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;

/// <summary>
/// Command to request and issue an electronic VAT invoice for a completed payment.
/// </summary>
public record CreateVatInvoiceCommand(
    Guid PaymentId,
    string BuyerCompanyName,
    string BuyerTaxCode,
    string BuyerAddress,
    string BuyerEmail,
    string? BuyerName = null,
    decimal? VatRate = null,
    Guid? ActorId = null,
    string? ActorEmail = null,
    string? IpAddress = null,
    string? UserAgent = null) : IRequest<VatInvoiceDto>;

