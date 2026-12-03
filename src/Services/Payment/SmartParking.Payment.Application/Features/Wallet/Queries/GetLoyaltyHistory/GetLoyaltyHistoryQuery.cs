using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltyHistory;

/// <summary>
/// Query to retrieve paginated loyalty point transactions for the authenticated user.
/// </summary>
/// <param name="UserId">User identifier.</param>
/// <param name="Page">1-based page number.</param>
/// <param name="PageSize">Page size (capped at 50).</param>
public sealed record GetLoyaltyHistoryQuery(
    Guid UserId,
    int Page = 1,
    int PageSize = 20) : IRequest<PagedLoyaltyTransactionsDto>;

/// <summary>
/// Handles retrieving paginated loyalty transaction history.
/// </summary>
public class GetLoyaltyHistoryQueryHandler : IRequestHandler<GetLoyaltyHistoryQuery, PagedLoyaltyTransactionsDto>
{
    private readonly ILoyaltyRepository _loyaltyRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetLoyaltyHistoryQueryHandler"/>.
    /// </summary>
    /// <param name="loyaltyRepository">Loyalty repository.</param>
    public GetLoyaltyHistoryQueryHandler(ILoyaltyRepository loyaltyRepository)
    {
        _loyaltyRepository = loyaltyRepository;
    }

    /// <summary>
    /// Executes the query and returns paginated loyalty transaction DTOs.
    /// </summary>
    /// <param name="request">Query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated loyalty transactions.</returns>
    public async Task<PagedLoyaltyTransactionsDto> Handle(GetLoyaltyHistoryQuery request, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 50);

        var (items, totalCount) = await _loyaltyRepository.GetPagedByUserIdAsync(
            request.UserId, page, pageSize, cancellationToken);

        var totalPages = totalCount == 0 ? 0 : (int)Math.Ceiling(totalCount / (double)pageSize);
        var dtos = items.Select(LoyaltyTransactionDto.FromEntity).ToList();

        return new PagedLoyaltyTransactionsDto(dtos, totalCount, page, pageSize, totalPages);
    }
}
