using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByReference;

/// <summary>
/// Query to find a payment transaction by either gateway reference (vnp_TxnRef / orderCode) or business order reference (SessionId/BookingId).
/// </summary>
/// <param name="Reference">Gateway or business reference.</param>
/// <param name="RequesterId">The authenticated caller; non-admin callers only see their own transactions.</param>
/// <param name="IsAdmin">True when the caller is an administrator.</param>
public record GetPaymentByReferenceQuery(string Reference, Guid? RequesterId, bool IsAdmin) : IRequest<PaymentTransactionDto?>;
