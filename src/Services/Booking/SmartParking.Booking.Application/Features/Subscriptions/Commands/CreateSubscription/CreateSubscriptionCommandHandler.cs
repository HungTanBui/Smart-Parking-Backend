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
/// Handles registration of a monthly parking subscription (Fixed or Random slot plan).
/// </summary>
public class CreateSubscriptionCommandHandler : IRequestHandler<CreateSubscriptionCommand, SubscriptionDto>
{
    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<CreateSubscriptionCommandHandler> _logger;
    private readonly BookingOptions _options;
    private readonly IVehicleOwnershipClient? _vehicleClient;

    /// <summary>
    /// Initializes a new instance of <see cref="CreateSubscriptionCommandHandler"/>.
    /// </summary>
    /// <param name="subscriptionRepository">Monthly subscription repository.</param>
    /// <param name="reservationRepository">Reservation repository for cross-checking slot conflicts.</param>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="options">Booking feature options.</param>
    /// <param name="vehicleClient">Optional vehicle client used to enforce EV/Hybrid compatibility for fixed EV bays.</param>
    public CreateSubscriptionCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        IReservationRepository reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        ILogger<CreateSubscriptionCommandHandler> logger,
        BookingOptions? options = null,
        IVehicleOwnershipClient? vehicleClient = null)
    {
        _subscriptionRepository = subscriptionRepository;
        _reservationRepository = reservationRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _options = options ?? new BookingOptions();
        _vehicleClient = vehicleClient;
    }

    /// <summary>
    /// Validates eligibility, reserves a fixed slot or checks random capacity quota, and saves the pending subscription.
    /// </summary>
    /// <param name="request">The create subscription command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created <see cref="SubscriptionDto"/>.</returns>
    public async Task<SubscriptionDto> Handle(CreateSubscriptionCommand request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var startUtc = DateTime.SpecifyKind(request.StartDate, DateTimeKind.Utc);
        var endUtc = startUtc.AddMonths(request.Months);
        var planType = string.Equals(request.PlanType, "Fixed", StringComparison.OrdinalIgnoreCase)
            ? SubscriptionPlanType.Fixed
            : SubscriptionPlanType.Random;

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

        var startsSoon = startUtc <= now.AddMinutes(15);
        BookableSlotInfo? fixedSlot = null;
        string? lotName = null;

        if (planType == SubscriptionPlanType.Fixed)
        {
            if (!request.SlotId.HasValue || request.SlotId.Value == Guid.Empty)
            {
                throw new BusinessRuleException(ErrorCodes.MSG_FIXED_SLOT_REQUIRED, ErrorCodes.CODE_FIXED_SLOT_REQUIRED);
            }

            var slotInfo = await _parkingSlotGateway.GetBookableSlotAsync(request.SlotId.Value, request.ParkingLotId, cancellationToken);
            if (slotInfo == null)
            {
                throw new NotFoundException(ErrorCodes.MSG_SLOT_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
            }

            var isUnavailablePermanently =
                slotInfo.SlotId == Guid.Empty ||
                !slotInfo.IsActive ||
                string.Equals(slotInfo.CurrentStatus, "Maintenance", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(slotInfo.CurrentStatus, "Unavailable", StringComparison.OrdinalIgnoreCase);

            if (isUnavailablePermanently || (startsSoon && !slotInfo.IsBookable))
            {
                throw new BusinessRuleException(
                    string.IsNullOrWhiteSpace(slotInfo.Reason) ? ErrorCodes.MSG_SLOT_NOT_AVAILABLE : slotInfo.Reason,
                    ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
            }

            if (_vehicleClient != null && SlotCompatibility.IsEvSlot(slotInfo.VehicleType))
            {
                var engineType = await _vehicleClient.GetEngineTypeByPlateAsync(request.PlateNumber, cancellationToken);
                if (!SlotCompatibility.IsCompatible(slotInfo.VehicleType, engineType))
                {
                    throw new BusinessRuleException(
                        ErrorCodes.MSG_EV_SLOT_REQUIRES_EV_OR_HYBRID,
                        ErrorCodes.CODE_VEHICLE_SLOT_TYPE_MISMATCH);
                }
            }

            if (await _reservationRepository.HasOverlappingReservationAsync(slotInfo.SlotId, startUtc, endUtc, cancellationToken) ||
                await _subscriptionRepository.HasOverlappingFixedSlotAsync(slotInfo.SlotId, startUtc, endUtc, excludeSubscriptionId: null, cancellationToken))
            {
                throw new ConflictException(ErrorCodes.MSG_SLOT_TIME_CONFLICT, ErrorCodes.CODE_SLOT_TIME_CONFLICT);
            }

            fixedSlot = slotInfo;
            lotName = slotInfo.ParkingLotName;
        }
        else
        {
            // Random plan: verify lot has usable capacity left after accounting for fixed slots & existing random subscriptions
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

            lotName = usableSlots[0].ParkingLotName;
        }

        // 4. Fetch monthly fee from Parking pricing policy
        var pricingTerms = await _parkingSlotGateway.GetLotPricingAsync(request.ParkingLotId, cancellationToken);

        var (subscription, initialOrder) = MonthlySubscription.CreatePending(
            request.UserId,
            request.ParkingLotId,
            lotName,
            planType,
            fixedSlot?.FloorId,
            fixedSlot?.ZoneId,
            fixedSlot?.SlotId,
            fixedSlot?.SlotCode,
            request.PlateNumber,
            request.VehicleType ?? "car4",
            startUtc,
            request.Months,
            pricingTerms.MonthlyFee,
            holdDurationMinutes: 15);

        await _subscriptionRepository.AddAsync(subscription, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // 5. Hold physical slot in Parking if Fixed & starting within 15 minutes
        if (planType == SubscriptionPlanType.Fixed && fixedSlot != null && startsSoon)
        {
            var holdResult = await _parkingSlotGateway.HoldSlotAsync(
                fixedSlot.SlotId,
                subscription.Id,
                initialOrder.HoldExpiresAt,
                request.UserId,
                subscription.PlateNumber,
                cancellationToken);

            if (!holdResult.Success)
            {
                _logger.LogWarning("ParkingService HoldSlot failed for subscription {SubscriptionId}: {Reason}",
                    subscription.Id, holdResult.Message);
                subscription.MarkAsFailed(holdResult.Message);
                initialOrder.MarkAsFailed(DateTime.UtcNow);
                await _unitOfWork.SaveChangesAsync(cancellationToken);

                throw new BusinessRuleException(
                    string.IsNullOrWhiteSpace(holdResult.Message) ? ErrorCodes.MSG_SLOT_NOT_AVAILABLE : holdResult.Message,
                    ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
            }
        }

        return SubscriptionDto.FromEntity(subscription, now);
    }
}
