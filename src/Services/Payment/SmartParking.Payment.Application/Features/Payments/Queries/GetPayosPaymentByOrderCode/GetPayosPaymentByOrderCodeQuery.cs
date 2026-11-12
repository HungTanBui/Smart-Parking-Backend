using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPayosPaymentByOrderCode;

/// <summary>
/// Query to retrieve payment transaction status by PayOS 64-bit integer OrderCode,
/// synchronizing with PayOS gateway in real-time if still Pending.
/// </summary>
/// <param name="OrderCode">The PayOS order code.</param>
/// <param name="RequesterId">The authenticated caller; non-admin callers only see their own transactions.</param>
/// <param name="IsAdmin">True when the caller is an administrator.</param>
public record GetPayosPaymentByOrderCodeQuery(long OrderCode, Guid? RequesterId, bool IsAdmin) : IRequest<PaymentTransactionDto?>;
