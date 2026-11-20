using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.CancelSubscription;

/// <summary>
/// Handles cancelling a pending monthly subscription and releasing any held fixed slot.
/// </summary>
public class CancelSubscriptionCommandHandler : IRequestHandler<CancelSubscriptionCommand, SubscriptionDto>
{
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>
    /// Initializes a new instance of <see cref="CancelSubscriptionCommandHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    public CancelSubscriptionCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork)
    {
        _subscriptionRepository = subscriptionRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Cancels the subscription if it is pending (or active and not yet started) and releases any held slot.
    /// </summary>
    /// <param name="request">The cancel command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="SubscriptionDto"/>.</returns>
    public async Task<SubscriptionDto> Handle(CancelSubscriptionCommand request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var subscription = await _subscriptionRepository.GetByIdAsync(request.SubscriptionId, cancellationToken);
        if (subscription == null || subscription.UserId != request.UserId)
        {
            throw new NotFoundException(ErrorCodes.MSG_SUBSCRIPTION_NOT_FOUND, ErrorCodes.CODE_SUBSCRIPTION_NOT_FOUND);
        }

        if (subscription.Status != SubscriptionStatus.Pending)
        {
            throw new BusinessRuleException(
                ErrorCodes.MSG_SUBSCRIPTION_CANNOT_BE_CANCELLED,
                ErrorCodes.CODE_SUBSCRIPTION_CANNOT_BE_CANCELLED);
        }

        subscription.Cancel(now, "Cancelled by user.");
        foreach (var order in subscription.Orders.Where(o => o.Status == SubscriptionOrderStatus.Pending))
        {
            order.Cancel(now);
            _subscriptionRepository.UpdateOrder(order);
        }

        _subscriptionRepository.Update(subscription);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (subscription.PlanType == SubscriptionPlanType.Fixed &&
            subscription.SlotId.HasValue &&
            subscription.StartDate <= now.AddMinutes(15))
        {
            await _parkingSlotGateway.ReleaseSlotHoldAsync(subscription.SlotId.Value, subscription.Id, cancellationToken);
        }

        return SubscriptionDto.FromEntity(subscription, now);
    }
}
