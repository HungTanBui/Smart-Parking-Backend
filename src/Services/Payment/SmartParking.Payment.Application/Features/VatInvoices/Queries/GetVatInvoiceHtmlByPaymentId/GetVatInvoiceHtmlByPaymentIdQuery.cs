using MediatR;

namespace SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceHtmlByPaymentId;

/// <summary>
/// Query to generate and return the printable HTML string for an electronic VAT invoice compliant with Circular 78.
/// </summary>
public record GetVatInvoiceHtmlByPaymentIdQuery(
    Guid PaymentId,
    Guid? ActorId = null,
    string? ActorEmail = null,
    string? IpAddress = null,
    string? UserAgent = null) : IRequest<string>;

