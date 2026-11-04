using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentHistory;

/// <summary>
/// Query to retrieve paginated payment transactions for a user.
/// </summary>
public record GetPaymentHistoryQuery(
    Guid UserId,
    PaymentStatus? Status = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PagedPaymentHistoryDto>;
