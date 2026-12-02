using MediatR;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.ExpirePendingSubscriptions;

/// <summary>
/// Handles expiring lapsed pending subscription orders and ended active subscriptions, triggering
/// full deposit refunds when a late payment completed on an expired subscription order.
/// </summary>
public class ExpirePendingSubscriptionsCommandHandler : IRequestHandler<ExpirePendingSubscriptionsCommand, int>
{
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBookingEventPublisher? _events;
    private readonly IPaymentStatusClient? _paymentClient;

    /// <summary>
    /// Initializes a new instance of <see cref="ExpirePendingSubscriptionsCommandHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="events">Optional integration event publisher for outbox refund events.</param>
    /// <param name="paymentClient">Optional synchronous Payment gRPC settlement client.</param>
    public ExpirePendingSubscriptionsCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        IBookingEventPublisher? events = null,
        IPaymentStatusClient? paymentClient = null)
    {
        _subscriptionRepository = subscriptionRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _events = events;
        _paymentClient = paymentClient;
    }

    /// <summary>
    /// Expires pending orders past their hold window and active subscriptions past their end date,
    /// and dispatches refund settlement for any expired pending orders.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of expired orders and subscriptions processed.</returns>
    public async Task<int> Handle(ExpirePendingSubscriptionsCommand request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var count = 0;
        var expiredToSettle = new List<(Guid OrderId, string Reason)>();

        var expiredOrders = await _subscriptionRepository.GetExpiredPendingOrdersAsync(now, cancellationToken);
        if (request.UserId.HasValue)
        {
            expiredOrders = expiredOrders.Where(o => o.UserId == request.UserId.Value).ToList();
        }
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

            var reason = $"đơn vé tháng {order.OrderCode} đã hết hạn";
            expiredToSettle.Add((order.Id, reason));

            if (_events != null)
            {
                await _events.RequestRefundAsync(order.Id, 100, reason, cancellationToken);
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

        if (_paymentClient != null && expiredToSettle.Count > 0)
        {
            foreach (var (orderId, reason) in expiredToSettle)
            {
                await _paymentClient.SettleReservationDepositsAsync(orderId, 100, reason, cancellationToken);
            }
        }

        return count;
    }
}
