using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.CancelSubscription;

/// <summary>
/// Handles cancelling a pending or not-yet-started active monthly subscription, releasing any held fixed slot,
/// publishing refund settlement events, and triggering synchronous deposit settlement.
/// </summary>
public class CancelSubscriptionCommandHandler : IRequestHandler<CancelSubscriptionCommand, SubscriptionDto>
{
    /// <summary>How early check-in/activation may lock the start window; also when a driver can no longer cancel.</summary>
    public const int CheckInWindowMinutes = 15;

    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly LotAccess? _lotAccess;
    private readonly IBookingEventPublisher? _events;
    private readonly IPaymentStatusClient? _paymentClient;
    private readonly INotificationSender? _notifications;

    /// <summary>
    /// Initializes a new instance of <see cref="CancelSubscriptionCommandHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="lotAccess">Optional per-lot permission checker for manager/admin cancellations.</param>
    /// <param name="events">Optional integration event publisher for outbox refund events.</param>
    /// <param name="paymentClient">Optional synchronous Payment gRPC settlement client.</param>
    /// <param name="notifications">Optional notification sender.</param>
    public CancelSubscriptionCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        LotAccess? lotAccess = null,
        IBookingEventPublisher? events = null,
        IPaymentStatusClient? paymentClient = null,
        INotificationSender? notifications = null)
    {
        _subscriptionRepository = subscriptionRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _lotAccess = lotAccess;
        _events = events;
        _paymentClient = paymentClient;
        _notifications = notifications;
    }

    /// <summary>
    /// Cancels the subscription if allowed by ownership/role, status, and start-time rules, releases any held fixed slot,
    /// publishes outbox refund events, synchronously settles deposits, and returns the updated <see cref="SubscriptionDto"/>.
    /// </summary>
    /// <param name="request">The cancel command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="SubscriptionDto"/> including refund outcome when settled.</returns>
    public async Task<SubscriptionDto> Handle(CancelSubscriptionCommand request, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptionRepository.GetByIdAsync(request.SubscriptionId, cancellationToken);
        if (subscription == null ||
            (subscription.UserId != request.Caller.UserId &&
             (_lotAccess == null || !await _lotAccess.CanManageAsync(request.Caller, subscription.ParkingLotId, cancellationToken))))
        {
            throw new NotFoundException(ErrorCodes.MSG_SUBSCRIPTION_NOT_FOUND, ErrorCodes.CODE_SUBSCRIPTION_NOT_FOUND);
        }

        if (subscription.Status is not (SubscriptionStatus.Pending or SubscriptionStatus.Active))
        {
            throw new BusinessRuleException(
                ErrorCodes.MSG_SUBSCRIPTION_CANNOT_BE_CANCELLED,
                ErrorCodes.CODE_SUBSCRIPTION_CANNOT_BE_CANCELLED);
        }

        var now = DateTime.UtcNow;
        if (subscription.Status == SubscriptionStatus.Active && now >= subscription.StartDate)
        {
            // Once the subscription validity window has started, the pass may already be in use.
            throw new BusinessRuleException(
                ErrorCodes.MSG_SUBSCRIPTION_ALREADY_STARTED,
                ErrorCodes.CODE_RESERVATION_ALREADY_STARTED);
        }

        var refundPercent = RefundPercent(subscription, request.Caller, now);
        if (subscription.Status == SubscriptionStatus.Active &&
            subscription.UserId == request.Caller.UserId &&
            now >= subscription.StartDate.AddMinutes(-CheckInWindowMinutes))
        {
            // Matches hourly booking check-in cutoff (15 minutes before start).
            throw new BusinessRuleException(
                ErrorCodes.MSG_SUBSCRIPTION_IN_CHECKIN_WINDOW,
                ErrorCodes.CODE_RESERVATION_ALREADY_STARTED);
        }

        var cancelReason = $"vé tháng {subscription.SubscriptionCode} đã bị huỷ";
        var ordersToSettle = new List<(Guid OrderId, int Percent)>();

        foreach (var order in subscription.Orders)
        {
            if (order.Status == SubscriptionOrderStatus.Pending)
            {
                order.Cancel(now);
                _subscriptionRepository.UpdateOrder(order);
                // Guard against concurrent gateway payment arriving while the subscription was still Pending (BUG-02).
                ordersToSettle.Add((order.Id, 100));
            }
            else if (order.Status == SubscriptionOrderStatus.Paid)
            {
                ordersToSettle.Add((order.Id, refundPercent));
            }
        }

        subscription.Cancel(now, cancelReason, refundPercent);
        _subscriptionRepository.Update(subscription);

        if (subscription.PlanType == SubscriptionPlanType.Fixed && subscription.SlotId.HasValue)
        {
            await _parkingSlotGateway.ReleaseSlotHoldAsync(subscription.SlotId.Value, subscription.Id, cancellationToken);
        }

        if (_events != null)
        {
            foreach (var (orderId, orderPercent) in ordersToSettle)
            {
                await _events.RequestRefundAsync(orderId, orderPercent, cancelReason, cancellationToken);
            }
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        long? totalRefunded = null;
        string? refundChannel = null;
        if (_paymentClient != null && ordersToSettle.Count > 0)
        {
            long walletTotal = 0;
            long cashTotal = 0;
            var anySettled = false;

            foreach (var (orderId, orderPercent) in ordersToSettle)
            {
                var settlement = await _paymentClient.SettleReservationDepositsAsync(
                    orderId,
                    orderPercent,
                    cancelReason,
                    cancellationToken);
                if (settlement == null)
                {
                    continue;
                }

                anySettled = true;
                walletTotal += settlement.WalletRefundedAmount;
                cashTotal += settlement.CashRefundQueuedAmount;

                if (settlement.RefundedAmount > 0 &&
                    settlement.WalletRefundedAmount == 0 &&
                    settlement.CashRefundQueuedAmount == 0)
                {
                    if (string.Equals(settlement.RefundChannel, "CashCounter", StringComparison.OrdinalIgnoreCase))
                    {
                        cashTotal += settlement.RefundedAmount;
                    }
                    else
                    {
                        walletTotal += settlement.RefundedAmount;
                    }
                }
            }

            if (anySettled)
            {
                totalRefunded = walletTotal + cashTotal;
                refundChannel = (walletTotal > 0, cashTotal > 0) switch
                {
                    (true, true) => "WalletAndCash",
                    (true, false) => "Wallet",
                    (false, true) => "CashCounter",
                    _ => "None"
                };
            }
        }

        if (_notifications != null)
        {
            await _notifications.SendAsync(ReservationNotifications.SubscriptionCancelled(subscription), cancellationToken);
        }

        return SubscriptionDto.FromEntity(subscription, now) with
        {
            RefundAmount = totalRefunded,
            RefundChannel = refundChannel
        };
    }

    /// <summary>
    /// Computes the cancellation refund percentage using the same rule as hourly bookings:
    /// a driver cancelling an active subscription more than 1 hour before start gets 100%, later gets 0%.
    /// Pending subscriptions or cancellations initiated by a lot manager/admin always return 100%.
    /// </summary>
    /// <param name="subscription">The subscription being cancelled.</param>
    /// <param name="caller">The signed-in caller.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <returns>100 or 0.</returns>
    private static int RefundPercent(MonthlySubscription subscription, LotCaller caller, DateTime nowUtc)
    {
        var cancelledByDriver = subscription.UserId == caller.UserId;
        if (subscription.Status != SubscriptionStatus.Active || !cancelledByDriver)
        {
            return 100;
        }

        return subscription.StartDate - nowUtc > TimeSpan.FromHours(1) ? 100 : 0;
    }
}
