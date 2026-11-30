using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;

/// <summary>
/// Handles registration of a monthly parking subscription (Random slot plan only).
/// </summary>
public class CreateSubscriptionCommandHandler : IRequestHandler<CreateSubscriptionCommand, SubscriptionDto>
{
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<CreateSubscriptionCommandHandler> _logger;
    private readonly BookingOptions _options;

    /// <summary>
    /// Initializes a new instance of <see cref="CreateSubscriptionCommandHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="reservationRepository">Unused legacy parameter kept for test compatibility.</param>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="options">Booking feature options.</param>
    /// <param name="vehicleClient">Unused legacy parameter kept for test compatibility.</param>
    public CreateSubscriptionCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        IReservationRepository? reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        ILogger<CreateSubscriptionCommandHandler> logger,
        BookingOptions? options = null,
        IVehicleOwnershipClient? vehicleClient = null)
    {
        _ = reservationRepository;
        _ = vehicleClient;
        _subscriptionRepository = subscriptionRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _options = options ?? new BookingOptions();
    }

    /// <summary>
    /// Validates eligibility, checks random capacity quota, and saves the pending subscription.
    /// </summary>
    /// <param name="request">The create subscription command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created <see cref="SubscriptionDto"/>.</returns>
    public async Task<SubscriptionDto> Handle(CreateSubscriptionCommand request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.PlanType) &&
            !string.Equals(request.PlanType, "Random", StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(
                ErrorCodes.MSG_SUBSCRIPTION_FIXED_PLAN_DISABLED,
                ErrorCodes.CODE_SUBSCRIPTION_FIXED_PLAN_DISABLED);
        }

        var now = DateTime.UtcNow;
        var startUtc = DateTime.SpecifyKind(request.StartDate, DateTimeKind.Utc);
        var endUtc = startUtc.AddMonths(request.Months);

        // 1. Prevent multiple pending subscription orders for the same user
        if (await _subscriptionRepository.HasActivePendingOrderByUserAsync(request.UserId, now, cancellationToken))
        {
            throw new ConflictException(
                ErrorCodes.MSG_ACTIVE_SUBSCRIPTION_ORDER_EXISTS,
                ErrorCodes.CODE_ACTIVE_SUBSCRIPTION_ORDER_EXISTS);
        }

        // 2. Prevent duplicate live subscription for the same plate at the same lot in the overlapping window
        if (await _subscriptionRepository.HasOverlappingPlateAtLotAsync(
                request.PlateNumber, request.ParkingLotId, startUtc, endUtc, excludeSubscriptionId: null, cancellationToken))
        {
            throw new ConflictException(
                ErrorCodes.MSG_SUBSCRIPTION_PLATE_CONFLICT,
                ErrorCodes.CODE_SUBSCRIPTION_PLATE_CONFLICT);
        }

        // 3. Policy consent check (consistent with Reservation flow)
        if (_options.RequirePolicyConsent &&
            await _parkingSlotGateway.HasAcceptedLotPolicyAsync(request.UserId, request.ParkingLotId, cancellationToken) == false)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_POLICY_NOT_ACCEPTED, ErrorCodes.CODE_POLICY_NOT_ACCEPTED);
        }

        // 4. Verify lot has usable capacity left after accounting for any legacy fixed slots & existing random subscriptions
        var allSlots = await _parkingSlotGateway.GetSlotsOfLotAsync(request.ParkingLotId, null, cancellationToken);
        var usableSlots = allSlots
            .Where(s => s.IsActive &&
                        !string.Equals(s.CurrentStatus, "Maintenance", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(s.CurrentStatus, "Unavailable", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (usableSlots.Count == 0)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_NO_SLOT_AVAILABLE, ErrorCodes.CODE_NO_SLOT_AVAILABLE);
        }

        var busyFixedSlotIds = await _subscriptionRepository.GetBusyFixedSlotIdsAsync(
            request.ParkingLotId, startUtc, endUtc, cancellationToken);
        var randomCount = await _subscriptionRepository.CountOverlappingRandomSubscriptionsAsync(
            request.ParkingLotId, startUtc, endUtc, excludeSubscriptionId: null, cancellationToken);

        var remainingQuota = usableSlots.Count - busyFixedSlotIds.Count - randomCount;
        if (remainingQuota <= 0)
        {
            throw new ConflictException(ErrorCodes.MSG_RANDOM_QUOTA_EXCEEDED, ErrorCodes.CODE_RANDOM_QUOTA_EXCEEDED);
        }

        var lotName = usableSlots[0].ParkingLotName;

        // 5. Fetch monthly fee from Parking pricing policy
        var pricingTerms = await _parkingSlotGateway.GetLotPricingAsync(request.ParkingLotId, cancellationToken);

        var (subscription, initialOrder) = MonthlySubscription.CreatePending(
            request.UserId,
            request.ParkingLotId,
            lotName,
            SubscriptionPlanType.Random,
            floorId: null,
            zoneId: null,
            slotId: null,
            slotCode: null,
            request.PlateNumber,
            request.VehicleType ?? "car4",
            startUtc,
            request.Months,
            pricingTerms.MonthlyFee,
            holdDurationMinutes: 15);

        await _subscriptionRepository.AddAsync(subscription, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created pending Random monthly subscription {SubscriptionId} for user {UserId}", subscription.Id, request.UserId);

        return SubscriptionDto.FromEntity(subscription, now);
    }
}
