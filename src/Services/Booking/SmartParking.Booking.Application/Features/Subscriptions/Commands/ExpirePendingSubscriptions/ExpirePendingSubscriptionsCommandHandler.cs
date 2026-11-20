using MediatR;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.ExpirePendingSubscriptions;

/// <summary>
/// Handles expiring lapsed pending subscription orders and ended active subscriptions.
/// </summary>
public class ExpirePendingSubscriptionsCommandHandler : IRequestHandler<ExpirePendingSubscriptionsCommand, int>
{
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// Initializes a new instance of <see cref="ExpirePendingSubscriptionsCommandHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    public ExpirePendingSubscriptionsCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork)
    {
        _subscriptionRepository = subscriptionRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Expires pending orders past their hold window and active subscriptions past their end date.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of expired orders and subscriptions processed.</returns>
    public async Task<int> Handle(ExpirePendingSubscriptionsCommand request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var count = 0;

        var expiredOrders = await _subscriptionRepository.GetExpiredPendingOrdersAsync(now, cancellationToken);
        foreach (var order in expiredOrders)
        {
            order.MarkAsExpired(now);
            _subscriptionRepository.UpdateOrder(order);

            if (order.OrderType == SubscriptionOrderType.Registration &&
                order.MonthlySubscription.Status == SubscriptionStatus.Pending)
            {
                order.MonthlySubscription.MarkHoldExpired(now);
                _subscriptionRepository.Update(order.MonthlySubscription);

                if (order.MonthlySubscription.PlanType == SubscriptionPlanType.Fixed &&
                    order.MonthlySubscription.SlotId.HasValue)
                {
                    await _parkingSlotGateway.ReleaseSlotHoldAsync(
                        order.MonthlySubscription.SlotId.Value,
                        order.MonthlySubscription.Id,
                        cancellationToken);
                }
            }

            count++;
        }

        var endedSubscriptions = await _subscriptionRepository.GetExpiredActiveSubscriptionsAsync(now, cancellationToken);
        foreach (var sub in endedSubscriptions)
        {
            sub.MarkPeriodExpired(now);
            _subscriptionRepository.Update(sub);
            count++;
        }

        if (count > 0)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return count;
    }
}
