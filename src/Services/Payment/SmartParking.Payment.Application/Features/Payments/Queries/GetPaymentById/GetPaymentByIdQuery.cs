using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;

/// <summary>
/// Query to retrieve a payment transaction by its primary GUID.
/// Enforces ownership for customers, admin override, and lot-scoped cash access for staff/managers.
/// </summary>
/// <param name="PaymentId">The transaction identifier.</param>
/// <param name="RequesterId">The authenticated caller.</param>
/// <param name="IsAdmin">True when the caller is an administrator.</param>
/// <param name="IsStaff">True when the caller has the Staff role.</param>
/// <param name="IsManager">True when the caller has the Manager role.</param>
public record GetPaymentByIdQuery(
    Guid PaymentId,
    Guid? RequesterId,
    bool IsAdmin,
    bool IsStaff = false,
    bool IsManager = false) : IRequest<PaymentTransactionDto?>;
