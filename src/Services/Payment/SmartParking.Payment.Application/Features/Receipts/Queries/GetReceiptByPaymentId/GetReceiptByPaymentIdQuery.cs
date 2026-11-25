using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptByPaymentId;

/// <summary>
/// Query to retrieve structured JSON receipt details for a payment transaction.
/// </summary>
public record GetReceiptByPaymentIdQuery(Guid PaymentId) : IRequest<PaymentReceiptDto>;

