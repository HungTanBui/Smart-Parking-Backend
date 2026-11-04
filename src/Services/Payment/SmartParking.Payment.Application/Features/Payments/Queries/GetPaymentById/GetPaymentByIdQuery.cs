using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;

/// <summary>
/// Query to retrieve a payment transaction by its primary GUID.
/// </summary>
public record GetPaymentByIdQuery(Guid PaymentId) : IRequest<PaymentTransactionDto?>;
