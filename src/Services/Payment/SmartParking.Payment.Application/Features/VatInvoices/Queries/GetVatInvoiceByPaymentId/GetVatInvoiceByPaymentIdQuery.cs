using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceByPaymentId;

/// <summary>
/// Query to retrieve structured JSON VAT invoice details by payment transaction ID.
/// </summary>
public record GetVatInvoiceByPaymentIdQuery(Guid PaymentId) : IRequest<VatInvoiceDto?>;

