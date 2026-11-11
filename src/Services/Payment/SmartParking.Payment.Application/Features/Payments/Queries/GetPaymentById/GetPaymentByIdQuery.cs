using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;

/// <summary>
/// Query to retrieve a payment transaction by its primary GUID.
/// Non-admin callers only see their own transactions.
/// </summary>
/// <param name="PaymentId">The transaction identifier.</param>
/// <param name="RequesterId">The authenticated caller.</param>
/// <param name="IsAdmin">True when the caller is an administrator.</param>
public record GetPaymentByIdQuery(Guid PaymentId, Guid? RequesterId, bool IsAdmin) : IRequest<PaymentTransactionDto?>;
