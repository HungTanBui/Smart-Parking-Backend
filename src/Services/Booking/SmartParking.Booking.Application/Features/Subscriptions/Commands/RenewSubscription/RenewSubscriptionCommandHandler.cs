using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.RenewSubscription;

/// <summary>
/// Handles creating a pending renewal order for an active or expired monthly subscription.
/// </summary>
public class RenewSubscriptionCommandHandler : IRequestHandler<RenewSubscriptionCommand, SubscriptionOrderDto>
{
    private static readonly InMemorySubscriptionQuotaLock DefaultQuotaLock = new();

    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly BookingOptions _options;
    private readonly ISubscriptionQuotaLock _quotaLock;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="RenewSubscriptionCommandHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="options">Optional booking feature options.</param>
    /// <param name="quotaLock">Optional per-lot concurrency lock for expired pass reactivation.</param>
    /// <param name="timeProvider">Optional clock provider.</param>
    public RenewSubscriptionCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        IReservationRepository reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        BookingOptions? options = null,
        ISubscriptionQuotaLock? quotaLock = null,
        TimeProvider? timeProvider = null)
    {
        _subscriptionRepository = subscriptionRepository;
        _reservationRepository = reservationRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _options = options ?? new BookingOptions();
        _quotaLock = quotaLock ?? DefaultQuotaLock;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Validates renewability and slot/quota availability, then creates a pending renewal order.
    /// Renewing an already-active pass for the same vehicle does not increase occupied slots and is not blocked
    /// by the lot-wide &lt; 30% cap; renewing an already-expired pass re-occupies a slot and must satisfy the cap.
    /// </summary>
    /// <param name="request">The renew subscription command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created <see cref="SubscriptionOrderDto"/>.</returns>
    public async Task<SubscriptionOrderDto> Handle(RenewSubscriptionCommand request, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var subscription = await _subscriptionRepository.GetByIdAsync(request.SubscriptionId, cancellationToken);
        if (subscription == null || subscription.UserId != request.UserId)
        {
            throw new NotFoundException(ErrorCodes.MSG_SUBSCRIPTION_NOT_FOUND, ErrorCodes.CODE_SUBSCRIPTION_NOT_FOUND);
        }

        if (!subscription.ActivatedAt.HasValue ||
            subscription.Status is SubscriptionStatus.Pending or SubscriptionStatus.Cancelled or SubscriptionStatus.Failed)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_SUBSCRIPTION_NOT_RENEWABLE, ErrorCodes.CODE_SUBSCRIPTION_NOT_RENEWABLE);
        }

        if (await _subscriptionRepository.HasActivePendingOrderByUserAsync(request.UserId, now, cancellationToken))
        {
            throw new ConflictException(
                ErrorCodes.MSG_ACTIVE_SUBSCRIPTION_ORDER_EXISTS,
                ErrorCodes.CODE_ACTIVE_SUBSCRIPTION_ORDER_EXISTS);
        }

        var baseStart = subscription.EndDate > now ? subscription.EndDate : now;
        var newEndDate = baseStart.AddMonths(request.Months);
        var isCurrentlyOccupyingSlot = subscription.Status == SubscriptionStatus.Active && subscription.EndDate > now;
        var usableCount = 0;

        if (subscription.PlanType == SubscriptionPlanType.Fixed && subscription.SlotId.HasValue)
        {
            var slotInfo = await _parkingSlotGateway.GetBookableSlotAsync(subscription.SlotId.Value, subscription.ParkingLotId, cancellationToken);
            if (slotInfo == null || !slotInfo.IsActive ||
                string.Equals(slotInfo.CurrentStatus, "Maintenance", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(slotInfo.CurrentStatus, "Unavailable", StringComparison.OrdinalIgnoreCase))
            {
                throw new BusinessRuleException(ErrorCodes.MSG_SLOT_NOT_AVAILABLE, ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
            }

            if (await _reservationRepository.HasOverlappingReservationAsync(subscription.SlotId.Value, baseStart, newEndDate, cancellationToken) ||
                await _subscriptionRepository.HasOverlappingFixedSlotAsync(
                    subscription.SlotId.Value, baseStart, newEndDate, excludeSubscriptionId: subscription.Id, cancellationToken))
            {
                throw new ConflictException(ErrorCodes.MSG_SLOT_TIME_CONFLICT, ErrorCodes.CODE_SLOT_TIME_CONFLICT);
            }
        }
        else if (subscription.PlanType == SubscriptionPlanType.Random)
        {
            var allSlots = await _parkingSlotGateway.GetSlotsOfLotAsync(subscription.ParkingLotId, null, cancellationToken);
            usableCount = allSlots.Count(s => s.IsActive &&
                !string.Equals(s.CurrentStatus, "Maintenance", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(s.CurrentStatus, "Unavailable", StringComparison.OrdinalIgnoreCase));

            if (usableCount <= 0)
            {
                throw new BusinessRuleException(ErrorCodes.MSG_LOT_CAPACITY_INVALID, ErrorCodes.CODE_LOT_CAPACITY_INVALID);
            }

            if (!isCurrentlyOccupyingSlot)
            {
                var preCheckOtherCount = await _subscriptionRepository.CountOverlappingLiveSubscriptionsAsync(
                    subscription.ParkingLotId, baseStart, newEndDate, now, excludeSubscriptionId: subscription.Id, cancellationToken);
                if (SubscriptionCapacityPolicy.WouldExceedLimit(
                        preCheckOtherCount, usableCount, _options.MaxLotCapacityPercent))
                {
                    throw new ConflictException(ErrorCodes.MSG_RANDOM_QUOTA_EXCEEDED, ErrorCodes.CODE_RANDOM_QUOTA_EXCEEDED);
                }
            }
        }

        var pricingTerms = await _parkingSlotGateway.GetLotPricingAsync(subscription.ParkingLotId, cancellationToken);

        var requiresQuotaLock = subscription.PlanType == SubscriptionPlanType.Random && !isCurrentlyOccupyingSlot;
        var order = requiresQuotaLock
            ? await _quotaLock.ExecuteWithLotLockAsync(subscription.ParkingLotId, async ct =>
            {
                if (await _subscriptionRepository.HasActivePendingOrderByUserAsync(request.UserId, now, ct))
                {
                    throw new ConflictException(
                        ErrorCodes.MSG_ACTIVE_SUBSCRIPTION_ORDER_EXISTS,
                        ErrorCodes.CODE_ACTIVE_SUBSCRIPTION_ORDER_EXISTS);
                }

                var lockedOtherCount = await _subscriptionRepository.CountOverlappingLiveSubscriptionsAsync(
                    subscription.ParkingLotId, baseStart, newEndDate, now, excludeSubscriptionId: subscription.Id, ct);
                if (SubscriptionCapacityPolicy.WouldExceedLimit(
                        lockedOtherCount, usableCount, _options.MaxLotCapacityPercent))
                {
                    throw new ConflictException(ErrorCodes.MSG_RANDOM_QUOTA_EXCEEDED, ErrorCodes.CODE_RANDOM_QUOTA_EXCEEDED);
                }

                var renewalOrder = subscription.CreateRenewalOrder(request.Months, pricingTerms.MonthlyFee, now, holdDurationMinutes: 15);
                await _subscriptionRepository.AddOrderAsync(renewalOrder, ct);
                _subscriptionRepository.Update(subscription);
                await _unitOfWork.SaveChangesAsync(ct);
                return renewalOrder;
            }, cancellationToken)
            : await SaveRenewalDirectlyAsync(subscription, request.Months, pricingTerms.MonthlyFee, now, cancellationToken);

        return SubscriptionOrderDto.FromEntity(order, now);
    }

    private async Task<Domain.Entities.SubscriptionOrder> SaveRenewalDirectlyAsync(
        Domain.Entities.MonthlySubscription subscription,
        int months,
        long monthlyFee,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var order = subscription.CreateRenewalOrder(months, monthlyFee, now, holdDurationMinutes: 15);
        await _subscriptionRepository.AddOrderAsync(order, cancellationToken);
        _subscriptionRepository.Update(subscription);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return order;
    }
}
