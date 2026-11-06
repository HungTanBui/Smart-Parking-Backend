using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetDebtPaymentBySession;

/// <summary>
/// Query to retrieve the latest debt settlement payment transaction for a parking session.
/// </summary>
/// <param name="SessionId">The parking session ID.</param>
public record GetDebtPaymentBySessionQuery(string SessionId) : IRequest<PaymentTransactionDto?>;

