using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetDebtPaymentBySession;

/// <summary>
/// Query to retrieve the latest debt settlement payment transaction for a parking session.
/// </summary>
/// <param name="SessionId">The parking session ID.</param>
/// <param name="RequesterId">The authenticated caller; non-admin callers only see their own payments.</param>
/// <param name="IsAdmin">True when the caller is an administrator.</param>
public record GetDebtPaymentBySessionQuery(string SessionId, Guid? RequesterId, bool IsAdmin) : IRequest<PaymentTransactionDto?>;

