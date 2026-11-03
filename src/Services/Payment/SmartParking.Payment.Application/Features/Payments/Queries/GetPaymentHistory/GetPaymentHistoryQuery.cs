using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentHistory;

/// <summary>
/// Query to retrieve paginated payment transactions for a user.
/// </summary>
public record GetPaymentHistoryQuery(
    Guid UserId,
    PaymentStatus? Status = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PagedPaymentHistoryDto>;

/// <summary>
/// Handler for GetPaymentHistoryQuery.
/// </summary>
public class GetPaymentHistoryHandler : IRequestHandler<GetPaymentHistoryQuery, PagedPaymentHistoryDto>
{
    private readonly IPaymentRepository _paymentRepository;

    /// <summary>
    /// Initializes a new instance of the GetPaymentHistoryHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    public GetPaymentHistoryHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    /// <summary>
    /// Handles retrieval of paginated transaction history.
    /// </summary>
    /// <param name="request">The query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated transaction history DTO.</returns>
    public async Task<PagedPaymentHistoryDto> Handle(GetPaymentHistoryQuery request, CancellationToken cancellationToken)
    {
        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize switch
        {
            < 1 => 10,
            > 100 => 100,
            _ => request.PageSize
        };

        var (items, totalCount) = await _paymentRepository.GetByUserIdPagedAsync(
            request.UserId,
            request.Status,
            page,
            pageSize,
            cancellationToken);

        var dtos = items.Select(PaymentTransactionDto.FromEntity).ToList();

        return new PagedPaymentHistoryDto(
            Items: dtos,
            TotalCount: totalCount,
            Page: page,
            PageSize: pageSize);
    }
}

