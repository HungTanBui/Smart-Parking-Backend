using MediatR;
using SmartParking.Booking.Application.Common.Models;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Queries.GetMySubscriptions;

/// <summary>
/// Query to retrieve paginated monthly subscriptions belonging to the current user.
/// </summary>
/// <param name="UserId">User identifier.</param>
/// <param name="Page">1-based page number.</param>
/// <param name="PageSize">Page size (capped at 50).</param>
/// <param name="Status">Optional subscription status filter.</param>
public sealed record GetMySubscriptionsQuery(
    Guid UserId,
    int Page = 1,
    int PageSize = 10,
    SubscriptionStatus? Status = null) : IRequest<PagedResult<SubscriptionDto>>;

/// <summary>
/// Handles retrieving paginated monthly subscriptions for a user.
/// </summary>
public class GetMySubscriptionsQueryHandler : IRequestHandler<GetMySubscriptionsQuery, PagedResult<SubscriptionDto>>
{
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetMySubscriptionsQueryHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    public GetMySubscriptionsQueryHandler(IMonthlySubscriptionRepository subscriptionRepository)
    {
        _subscriptionRepository = subscriptionRepository;
    }

    /// <summary>
    /// Executes the query and returns paginated <see cref="SubscriptionDto"/> items.
    /// </summary>
    /// <param name="request">The query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged result of subscriptions.</returns>
    public async Task<PagedResult<SubscriptionDto>> Handle(GetMySubscriptionsQuery request, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 50);

        var (items, total) = await _subscriptionRepository.GetByUserIdAsync(
            request.UserId, request.Status, page, pageSize, cancellationToken);

        var now = DateTime.UtcNow;
        var dtos = items.Select(x => SubscriptionDto.FromEntity(x, now)).ToList();

        return new PagedResult<SubscriptionDto>(dtos, page, pageSize, total);
    }
}
