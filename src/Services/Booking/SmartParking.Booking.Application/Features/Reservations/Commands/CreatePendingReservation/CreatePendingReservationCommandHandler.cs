using SmartParking.Booking.Application.Features.Reservations.Commands.ExpirePendingReservations;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.Common.Time;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Common;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;

/// <summary>
/// Handles creation of a 15-minute pending reservation, calculates total fee,
/// saves the reservation record, and coordinates holding the slot in Parking Service.
/// </summary>
public class CreatePendingReservationCommandHandler : IRequestHandler<CreatePendingReservationCommand, ReservationDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly INotificationSender _notifications;
    private readonly ILogger<CreatePendingReservationCommandHandler> _logger;
    private readonly ISessionActivityClient _sessionActivity;
    private readonly ISender? _sender;
    private readonly BookingOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly IVehicleOwnershipClient? _vehicleClient;
    private readonly IPaymentStatusClient? _paymentClient;

    /// <summary>
    /// Initializes a new instance of <see cref="CreatePendingReservationCommandHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="parkingSlotGateway">Gateway to Parking microservice.</param>
    /// <param name="unitOfWork">Unit of work for persistence.</param>
    /// <param name="notifications">Notification sender.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="sessionActivity">Active parking session lookup.</param>
    /// <param name="sender">Mediator used to expire a lapsed pending booking inline (optional).</param>
    /// <param name="options">Booking switches (policy consent check on or off); defaults to the check on.</param>
    /// <param name="vehicleClient">Optional vehicle client used to verify EV/Hybrid engine compatibility with EV bays.</param>
    /// <param name="timeProvider">Clock used for "now"; defaults to the system clock.</param>
    /// <param name="paymentClient">Optional payment client used to validate loyalty vouchers.</param>
    public CreatePendingReservationCommandHandler(
        IReservationRepository reservationRepository,
        IParkingSlotGateway parkingSlotGateway,
        IUnitOfWork unitOfWork,
        INotificationSender notifications,
        ILogger<CreatePendingReservationCommandHandler> logger,
        ISessionActivityClient sessionActivity,
        ISender? sender = null,
        BookingOptions? options = null,
        IVehicleOwnershipClient? vehicleClient = null,
        TimeProvider? timeProvider = null,
        IPaymentStatusClient? paymentClient = null)
    {
        _reservationRepository = reservationRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _unitOfWork = unitOfWork;
        _notifications = notifications;
        _logger = logger;
        _sessionActivity = sessionActivity;
        _sender = sender;
        // Optional so existing call sites keep compiling; DI injects the registered BookingOptions.
        _options = options ?? new BookingOptions();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _vehicleClient = vehicleClient;
        _paymentClient = paymentClient;
    }

    /// <summary>
    /// Creates a pending reservation for an eligible slot and compensates if an immediate hold fails.
    /// </summary>
    /// <param name="request">The create reservation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Created reservation DTO.</returns>
    public async Task<ReservationDto> Handle(CreatePendingReservationCommand request, CancellationToken cancellationToken)
    {
        // A lapsed hold still counts as Pending (and fills the one-Pending-per-user index) until the worker runs;
        // run the same expiry now so the driver is not blocked by a booking that is already over (DRV-03).
        if (_sender != null && await _reservationRepository.HasLapsedPendingReservationAsync(request.UserId, cancellationToken))
        {
            try
            {
                // CancellationToken.None: a client disconnect must not leave a released hold on a still-Pending row.
                await _sender.Send(new ExpirePendingReservationsCommand(request.UserId), CancellationToken.None);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The worker may be expiring the same row right now; this request's context is no longer clean.
                _logger.LogWarning(ex, "Inline expiry of lapsed pending booking failed for user {UserId}", request.UserId);
                throw new ConflictException(ErrorCodes.MSG_ACTIVE_RESERVATION_EXISTS, ErrorCodes.CODE_ACTIVE_RESERVATION_EXISTS);
            }
        }

        // Same UTC rule as the quote, so both price the same instant (SEC-PEAK-05).
        request = request with { StartTime = ReservationTime.ToUtc(request.StartTime), EndTime = ReservationTime.ToUtc(request.EndTime) };

        // 1. Verify user does not already have an active pending reservation
        var hasActivePending = await _reservationRepository.HasActivePendingReservationAsync(request.UserId, cancellationToken);
        if (hasActivePending)
        {
            throw new ConflictException(ErrorCodes.MSG_ACTIVE_RESERVATION_EXISTS, ErrorCodes.CODE_ACTIVE_RESERVATION_EXISTS,
                await DescribeActivePendingAsync(request.UserId, cancellationToken));
        }

        if (request.IsMonthly)
        {
            request = request with { EndTime = request.StartTime.AddMonths(1) };
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var startsSoon = request.StartTime <= now.AddMinutes(15);

        // Match the physical hold window; a later booking does not take a second place now.
        if (startsSoon &&
            await _sessionActivity.HasActiveSessionAsync(request.PlateNumber, cancellationToken))
        {
            throw new ConflictException(ErrorCodes.MSG_PLATE_CURRENTLY_PARKED, ErrorCodes.CODE_PLATE_CURRENTLY_PARKED);
        }

        // One car cannot hold two booked places at once; check-in would match only the earliest one.
        var blocking = await _reservationRepository.FindOverlappingReservationForPlateAsync(request.PlateNumber, request.StartTime, request.EndTime, cancellationToken);
        if (blocking != null)
        {
            throw new ConflictException(ErrorCodes.MSG_PLATE_TIME_CONFLICT, ErrorCodes.CODE_PLATE_TIME_CONFLICT,
                ConflictingReservationDto.From(blocking, DateTime.UtcNow));
        }

        // 1b. The customer must have accepted the lot's policy in force. Checked after the plate rules above (so their
        // errors and checks come first, as before) and before any slot is picked, held or saved.
        // Null (lot unknown to Parking) falls through so the steps below report it exactly as before.
        // Switched off (BOOKING_REQUIRE_POLICY_CONSENT=false): Parking is not asked, the flow is the one before the feature.
        if (_options.RequirePolicyConsent &&
            await _parkingSlotGateway.HasAcceptedLotPolicyAsync(request.UserId, request.ParkingLotId, cancellationToken) == false)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_POLICY_NOT_ACCEPTED, ErrorCodes.CODE_POLICY_NOT_ACCEPTED);
        }

        // 2. Resolve bookable slot
        BookableSlotInfo slot;
        if (request.SlotId.HasValue)
        {
            var slotInfo = await _parkingSlotGateway.GetBookableSlotAsync(request.SlotId.Value, request.ParkingLotId, cancellationToken);
            if (slotInfo == null)
            {
                throw new NotFoundException(ErrorCodes.MSG_SLOT_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
            }

            if (!SlotBookingEligibility.CanReserve(slotInfo, startsSoon) || (startsSoon && !slotInfo.IsBookable))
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
            else if (!SlotBookingEligibility.IsCompatibleForManualSelection(slotInfo.VehicleType, request.VehicleType, request.IsMonthly))
            {
                throw new BusinessRuleException(
                    "Ô đỗ này không phù hợp với loại phương tiện của bạn. Vui lòng chọn ô phù hợp.",
                    ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
            }

            slot = slotInfo;
        }
        else
        {
            slot = await PickFreeSlotAsync(request, startsSoon, cancellationToken);
        }

        // 3. Check for overlapping reservations in Booking database
        if (await _reservationRepository.HasOverlappingReservationAsync(slot.SlotId, request.StartTime, request.EndTime, cancellationToken))
        {
            throw new ConflictException(ErrorCodes.MSG_SLOT_TIME_CONFLICT, ErrorCodes.CODE_SLOT_TIME_CONFLICT);
        }

        // 4. Fetch pricing and calculate total fee with the quote's function: an hourly booking pays the time inside peak
        // windows by segment, locked now (the booked slot is checked in at x1.0, so nothing is charged twice).
        // Monthly passes keep their flat price.
        long originalAmount;
        long baseAmount;
        long overnightAmount = 0;
        long peakSurchargeVnd = 0;
        var peakMinutes = 0;
        if (request.IsMonthly)
        {
            var monthlyTerms = await _parkingSlotGateway.GetLotPricingAsync(request.ParkingLotId, cancellationToken);
            if (monthlyTerms.MonthlyFee <= 0)
            {
                throw new ServiceUnavailableException("Bãi đỗ xe chưa cấu hình biểu phí vé tháng hợp lệ.");
            }

            originalAmount = monthlyTerms.MonthlyFee;
            baseAmount = monthlyTerms.MonthlyFee;
        }
        else
        {
            var (_, fee) = await ReservationPricing.PriceHourlyAsync(
                _parkingSlotGateway, request.ParkingLotId, request.StartTime, request.EndTime, cancellationToken);
            originalAmount = fee.Total;
            baseAmount = fee.BaseTimeFee;
            overnightAmount = fee.OvernightFee;
            peakSurchargeVnd = fee.PeakSurcharge;
            peakMinutes = fee.PeakMinutes;
        }

        var (normalizedVoucherCode, discountAmount) = await ReservationVoucherEvaluator.EvaluateAsync(
            request.UserId,
            request.VoucherCode,
            originalAmount,
            slot.ParkingLotName,
            request.PaymentMethod,
            _paymentClient,
            cancellationToken);

        var totalAmount = Math.Max(0, originalAmount - discountAmount);

        // 5. Create reservation entity
        var reservation = Reservation.CreatePending(
            request.ParkingLotId,
            slot.FloorId,
            slot.ZoneId,
            slot.SlotId,
            slot.SlotCode,
            request.UserId,
            request.PlateNumber,
            request.VehicleType ?? "car4",
            request.StartTime,
            request.EndTime,
            totalAmount,
            holdDurationMinutes: 15,
            bookingType: request.IsMonthly ? BookingType.Monthly : BookingType.Hourly,
            parkingLotName: slot.ParkingLotName,
            peakSurchargeVnd: peakSurchargeVnd,
            peakMinutes: peakMinutes,
            originalAmount: originalAmount,
            baseAmount: baseAmount,
            overnightAmount: overnightAmount,
            voucherCode: normalizedVoucherCode,
            discountAmount: discountAmount);

        // 6. Save Pending reservation first in Booking DB
        await _reservationRepository.AddAsync(reservation, cancellationToken);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            // Two requests passed the "no Pending yet" check at the same time; the filtered unique index lets one win (B-02).
            throw new ConflictException(ErrorCodes.MSG_ACTIVE_RESERVATION_EXISTS, ErrorCodes.CODE_ACTIVE_RESERVATION_EXISTS);
        }

        // Concurrent requests can both pass the overlap checks above. Re-check after our row is committed: whoever sees
        // another live overlap gives way, so two bookings never both survive (DRV-01).
        var earlier = await _reservationRepository.FindOtherLiveOverlapAsync(reservation, cancellationToken);
        if (earlier != null)
        {
            reservation.MarkAsFailed("Concurrent booking for the same slot or plate won.");
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            if (earlier.SlotId == reservation.SlotId)
            {
                throw new ConflictException(ErrorCodes.MSG_SLOT_TIME_CONFLICT, ErrorCodes.CODE_SLOT_TIME_CONFLICT);
            }

            throw new ConflictException(ErrorCodes.MSG_PLATE_TIME_CONFLICT, ErrorCodes.CODE_PLATE_TIME_CONFLICT,
                ConflictingReservationDto.From(earlier, DateTime.UtcNow));
        }

        // 7. Hold the slot while payment is pending only when the booking starts within the hold window.
        // A later booking is protected by Booking's own overlap check; a physical hold now would block the slot
        // for everyone until this booking ends (B-01). HoldUpcomingReservations places the hold shortly before start.
        if (startsSoon)
        {
            var holdResult = await _parkingSlotGateway.HoldSlotAsync(
                slot.SlotId,
                reservation.Id,
                reservation.HoldExpiresAt,
                request.UserId,
                request.PlateNumber,
                cancellationToken);

            if (!holdResult.Success)
            {
                _logger.LogWarning("ParkingService HoldSlot failed for reservation {ReservationId}: {Reason}", reservation.Id, holdResult.Message);
                reservation.MarkAsFailed(holdResult.Message);
                await _unitOfWork.SaveChangesAsync(cancellationToken);

                throw new BusinessRuleException(
                    string.IsNullOrWhiteSpace(holdResult.Message) ? ErrorCodes.MSG_SLOT_NOT_AVAILABLE : holdResult.Message,
                    ErrorCodes.CODE_SLOT_NOT_AVAILABLE);
            }
        }

        // 8. Fire-and-forget notification delivery
        await _notifications.SendAsync(ReservationNotifications.Created(reservation), cancellationToken);

        return ReservationDto.FromEntity(reservation, now);
    }

    /// <summary>
    /// Selects the first live compatible eligible slot without an overlapping reservation.
    /// Gas vehicles never get auto-assigned to EV charging bays; EV and Hybrid vehicles may receive Standard or EV bays.
    /// </summary>
    /// <param name="request">The lot and desired booking window.</param>
    /// <param name="startsSoon">Whether the booking starts within the physical hold window.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The eligible compatible slot to reserve.</returns>
    private async Task<BookableSlotInfo> PickFreeSlotAsync(CreatePendingReservationCommand request, bool startsSoon, CancellationToken cancellationToken)
    {
        var allSlots = await _parkingSlotGateway.GetSlotsOfLotAsync(request.ParkingLotId, null, cancellationToken);
        var busySlotIds = await _reservationRepository.GetBusySlotIdsAsync(request.ParkingLotId, request.StartTime, request.EndTime, cancellationToken);
        var engineType = _vehicleClient != null
            ? await _vehicleClient.GetEngineTypeByPlateAsync(request.PlateNumber, cancellationToken)
            : null;
        var effectiveVehicleType = !string.IsNullOrWhiteSpace(engineType) ? engineType : request.VehicleType;

        return allSlots
            .Where(s => !busySlotIds.Contains(s.SlotId) &&
                        SlotBookingEligibility.CanReserve(s, startsSoon) &&
                        (_vehicleClient != null
                            ? SlotCompatibility.IsCompatible(s.VehicleType, engineType) &&
                              SlotBookingEligibility.IsCompatibleForAutoAssign(s.VehicleType, effectiveVehicleType, request.IsMonthly)
                            : SlotBookingEligibility.IsCompatibleForAutoAssign(s.VehicleType, request.VehicleType, request.IsMonthly)))
            .OrderBy(s => SlotBookingEligibility.AutoAssignPriority(s.VehicleType, effectiveVehicleType))
            .ThenBy(s => s.FloorNumber)
            .ThenBy(s => s.SlotCode, StringComparer.Ordinal)
            .FirstOrDefault()
            ?? throw new BusinessRuleException(ErrorCodes.MSG_NO_SLOT_AVAILABLE, ErrorCodes.CODE_NO_SLOT_AVAILABLE);
    }

    // The pending booking that blocks a new one, so the client can offer "pay it" or "cancel it".
    private async Task<ConflictingReservationDto?> DescribeActivePendingAsync(Guid userId, CancellationToken cancellationToken)
    {
        var pending = await _reservationRepository.GetLivePendingByUserIdAsync(userId, cancellationToken);
        return pending == null ? null : ConflictingReservationDto.From(pending, DateTime.UtcNow);
    }
}
