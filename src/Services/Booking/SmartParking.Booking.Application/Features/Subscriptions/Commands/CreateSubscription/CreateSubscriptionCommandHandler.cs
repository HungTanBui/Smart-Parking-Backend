using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ExpirePendingSubscriptions;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;

/// <summary>
/// Handles registration of a monthly parking subscription (Random slot plan only).
/// </summary>
public class CreateSubscriptionCommandHandler : IRequestHandler<CreateSubscriptionCommand, SubscriptionDto>
{
    private static readonly InMemorySubscriptionQuotaLock DefaultQuotaLock = new();

    private readonly IMonthlySubscriptionRepository _subscriptionRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<CreateSubscriptionCommandHandler> _logger;
    private readonly BookingOptions _options;
    private readonly ISubscriptionQuotaLock _quotaLock;
    private readonly ISender? _sender;
    private readonly TimeProvider _timeProvider;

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
    /// <param name="quotaLock">Optional per-lot concurrency lock serializing quota check and insert.</param>
    /// <param name="sender">Optional MediatR sender for inline expiry of lapsed pending subscription holds.</param>
    /// <param name="timeProvider">Optional clock provider for UTC comparisons.</param>
    public CreateSubscriptionCommandHandler(
        IMonthlySubscriptionRepository subscriptionRepository,
        IReservationRepository? reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        ILogger<CreateSubscriptionCommandHandler> logger,
        BookingOptions? options = null,
        IVehicleOwnershipClient? vehicleClient = null,
        ISubscriptionQuotaLock? quotaLock = null,
        ISender? sender = null,
        TimeProvider? timeProvider = null)
    {
        _ = reservationRepository;
        _ = vehicleClient;
        _subscriptionRepository = subscriptionRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _options = options ?? new BookingOptions();
        _quotaLock = quotaLock ?? DefaultQuotaLock;
        _sender = sender;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Validates eligibility, enforces strict &lt; 30% per-lot subscription capacity under a per-lot concurrency lock,
    /// and saves the pending subscription.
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

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var startUtc = DateTime.SpecifyKind(request.StartDate, DateTimeKind.Utc);
        var endUtc = startUtc.AddMonths(request.Months);

        // Expire any lapsed pending subscription orders for this user inline so expired holds do not block them.
        if (_sender != null && await _subscriptionRepository.HasLapsedPendingOrderByUserAsync(request.UserId, now, cancellationToken))
        {
            try
            {
                await _sender.Send(new ExpirePendingSubscriptionsCommand(request.UserId), CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Inline expiry of lapsed pending subscription failed for user {UserId}", request.UserId);
            }
        }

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

        // 4. Verify lot has valid usable capacity and pre-check < 30% lot quota before acquiring DB lock
        var allSlots = await _parkingSlotGateway.GetSlotsOfLotAsync(request.ParkingLotId, null, cancellationToken);
        var usableSlots = allSlots
            .Where(s => s.IsActive &&
                        !string.Equals(s.CurrentStatus, "Maintenance", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(s.CurrentStatus, "Unavailable", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (usableSlots.Count == 0)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_LOT_CAPACITY_INVALID, ErrorCodes.CODE_LOT_CAPACITY_INVALID);
        }

        var preCheckOccupiedCount = await _subscriptionRepository.CountOverlappingLiveSubscriptionsAsync(
            request.ParkingLotId, startUtc, endUtc, now, excludeSubscriptionId: null, cancellationToken);
        if (SubscriptionCapacityPolicy.WouldExceedLimit(
                preCheckOccupiedCount, usableSlots.Count, _options.MaxLotCapacityPercent))
        {
            throw new ConflictException(ErrorCodes.MSG_RANDOM_QUOTA_EXCEEDED, ErrorCodes.CODE_RANDOM_QUOTA_EXCEEDED);
        }

        var lotName = usableSlots[0].ParkingLotName;

        // 5. Fetch monthly fee from Parking pricing policy (outside the DB lock)
        var pricingTerms = await _parkingSlotGateway.GetLotPricingAsync(request.ParkingLotId, cancellationToken);

        // 6. Re-verify inside per-lot lock and persist atomically so concurrent requests cannot breach the < 30% cap
        var created = await _quotaLock.ExecuteWithLotLockAsync(request.ParkingLotId, async ct =>
        {
            if (await _subscriptionRepository.HasActivePendingOrderByUserAsync(request.UserId, now, ct))
            {
                throw new ConflictException(
                    ErrorCodes.MSG_ACTIVE_SUBSCRIPTION_ORDER_EXISTS,
                    ErrorCodes.CODE_ACTIVE_SUBSCRIPTION_ORDER_EXISTS);
            }

            if (await _subscriptionRepository.HasOverlappingPlateAtLotAsync(
                    request.PlateNumber, request.ParkingLotId, startUtc, endUtc, excludeSubscriptionId: null, ct))
            {
                throw new ConflictException(
                    ErrorCodes.MSG_SUBSCRIPTION_PLATE_CONFLICT,
                    ErrorCodes.CODE_SUBSCRIPTION_PLATE_CONFLICT);
            }

            var lockedOccupiedCount = await _subscriptionRepository.CountOverlappingLiveSubscriptionsAsync(
                request.ParkingLotId, startUtc, endUtc, now, excludeSubscriptionId: null, ct);

            if (SubscriptionCapacityPolicy.WouldExceedLimit(
                    lockedOccupiedCount, usableSlots.Count, _options.MaxLotCapacityPercent))
            {
                throw new ConflictException(ErrorCodes.MSG_RANDOM_QUOTA_EXCEEDED, ErrorCodes.CODE_RANDOM_QUOTA_EXCEEDED);
            }

            var (subscription, _) = MonthlySubscription.CreatePending(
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

            await _subscriptionRepository.AddAsync(subscription, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return subscription;
        }, cancellationToken);

        _logger.LogInformation("Created pending Random monthly subscription {SubscriptionId} for user {UserId}", created.Id, request.UserId);

        return SubscriptionDto.FromEntity(created, now);
    }
}
