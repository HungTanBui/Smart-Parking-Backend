using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByReference;

/// <summary>
/// Query to find a payment transaction by either gateway reference (vnp_TxnRef / orderCode) or business order reference (SessionId/BookingId).
/// </summary>
public record GetPaymentByReferenceQuery(string Reference) : IRequest<PaymentTransactionDto?>;
