using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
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
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// Initializes a new instance of <see cref="RenewSubscriptionCommandHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    public RenewSubscriptionCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        IReservationRepository reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork)
    {
        _subscriptionRepository = subscriptionRepository;
        _reservationRepository = reservationRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Validates renewability and slot/quota availability, then creates a pending renewal order.
    /// </summary>
    /// <param name="request">The renew subscription command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created <see cref="SubscriptionOrderDto"/>.</returns>
    public async Task<SubscriptionOrderDto> Handle(RenewSubscriptionCommand request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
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
            var usableCount = allSlots.Count(s => s.IsActive &&
                !string.Equals(s.CurrentStatus, "Maintenance", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(s.CurrentStatus, "Unavailable", StringComparison.OrdinalIgnoreCase));

            var busyFixedSlotIds = await _subscriptionRepository.GetBusyFixedSlotIdsAsync(
                subscription.ParkingLotId, baseStart, newEndDate, cancellationToken);
            var randomCount = await _subscriptionRepository.CountOverlappingRandomSubscriptionsAsync(
                subscription.ParkingLotId, baseStart, newEndDate, excludeSubscriptionId: subscription.Id, cancellationToken);

            if (usableCount - busyFixedSlotIds.Count - randomCount <= 0)
            {
                throw new ConflictException(ErrorCodes.MSG_RANDOM_QUOTA_EXCEEDED, ErrorCodes.CODE_RANDOM_QUOTA_EXCEEDED);
            }
        }

        var pricingTerms = await _parkingSlotGateway.GetLotPricingAsync(subscription.ParkingLotId, cancellationToken);
        var order = subscription.CreateRenewalOrder(request.Months, pricingTerms.MonthlyFee, now, holdDurationMinutes: 15);

        await _subscriptionRepository.AddOrderAsync(order, cancellationToken);
        _subscriptionRepository.Update(subscription);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return SubscriptionOrderDto.FromEntity(order, now);
    }
}
