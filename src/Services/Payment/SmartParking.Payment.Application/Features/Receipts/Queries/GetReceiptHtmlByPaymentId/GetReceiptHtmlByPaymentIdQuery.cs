using MediatR;

namespace SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptHtmlByPaymentId;

/// <summary>
/// Query to generate and return the printable HTML string for a payment receipt.
/// </summary>
public record GetReceiptHtmlByPaymentIdQuery(
    Guid PaymentId,
    Guid? ActorId = null,
    string? ActorEmail = null,
    string? IpAddress = null,
    string? UserAgent = null) : IRequest<string>;

