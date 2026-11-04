using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPayosPaymentByOrderCode;

/// <summary>
/// Query to retrieve payment transaction status by PayOS 64-bit integer OrderCode,
/// synchronizing with PayOS gateway in real-time if still Pending.
/// </summary>
public record GetPayosPaymentByOrderCodeQuery(long OrderCode) : IRequest<PaymentTransactionDto?>;
