using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionById;

/// <summary>
/// Query to retrieve a single monthly subscription by ID for its owner.
/// </summary>
/// <param name="SubscriptionId">Subscription identifier.</param>
/// <param name="UserId">Requesting user identifier.</param>
public sealed record GetSubscriptionByIdQuery(Guid SubscriptionId, Guid UserId) : IRequest<SubscriptionDto>;

/// <summary>
/// Handles retrieving a monthly subscription by ID.
/// </summary>
public class GetSubscriptionByIdQueryHandler : IRequestHandler<GetSubscriptionByIdQuery, SubscriptionDto>
{
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetSubscriptionByIdQueryHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    public GetSubscriptionByIdQueryHandler(IMonthlySubscriptionRepository subscriptionRepository)
    {
        _subscriptionRepository = subscriptionRepository;
    }

    /// <summary>
    /// Returns the subscription DTO if owned by <paramref name="request"/>.<c>UserId</c>.
    /// </summary>
    /// <param name="request">The query request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The <see cref="SubscriptionDto"/>.</returns>
    public async Task<SubscriptionDto> Handle(GetSubscriptionByIdQuery request, CancellationToken cancellationToken)
    {
        var entity = await _subscriptionRepository.GetByIdAsync(request.SubscriptionId, cancellationToken);
        if (entity == null || entity.UserId != request.UserId)
        {
            throw new NotFoundException(ErrorCodes.MSG_SUBSCRIPTION_NOT_FOUND, ErrorCodes.CODE_SUBSCRIPTION_NOT_FOUND);
        }

        return SubscriptionDto.FromEntity(entity, DateTime.UtcNow);
    }
}
