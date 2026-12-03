using MediatR;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetBookingForGrpc;

public sealed record BookingForGrpcDto(
    Guid ReservationId,
    string ReservationCode,
    Guid UserId,
    Guid ParkingLotId,
    Guid SlotId,
    string SlotCode,
    string PlateNumber,
    string Status,
    long TotalAmount,
    bool IsHoldExpired,
    DateTime HoldExpiresAt,
    DateTime StartTime,
    DateTime EndTime,
    DateTime? CancelledAt = null,
    int? CancellationRefundPercent = null,
    string OrderKind = "Reservation",
    Guid? ConfirmedPaymentTransactionId = null,
    string BookingType = "Hourly",
    bool IsExtensionOrder = false,
    long ExtensionAmount = 0,
    DateTime? PaidEndTime = null,
    IReadOnlyList<Guid>? ExtensionIds = null);

/// <summary>The booking a plate can enter a lot with now.</summary>
/// <param name="ReservationId">Booking id.</param>
/// <param name="SlotId">Booked slot.</param>
/// <param name="SlotCode">Booked slot code.</param>
/// <param name="UserId">Customer.</param>
/// <param name="StartTime">Start (UTC).</param>
/// <param name="EndTime">End (UTC); for a monthly pass, the day it stops covering stays.</param>
/// <param name="TotalAmount">Amount prepaid (VND).</param>
/// <param name="ReservationCode">Code shown to the customer.</param>
/// <param name="BookingType">"Hourly" or "Monthly".</param>
/// <param name="SegmentedPricing">Whether the price was computed with time-segmented peak pricing (false for bookings
/// made before it).</param>
public sealed record ActiveBookingForCheckInDto(
    Guid ReservationId,
    Guid SlotId,
    string SlotCode,
    Guid UserId,
    DateTime StartTime,
    DateTime EndTime,
    long TotalAmount = 0,
    string ReservationCode = "",
    string BookingType = "Hourly",
    bool SegmentedPricing = false,
    DateTime? PaidEndTime = null);

public sealed record GetBookingForGrpcQuery(Guid ReservationId) : IRequest<BookingForGrpcDto?>;

/// <summary>
/// Looks up the confirmed booking of a plate in a lot around <paramref name="AtUtc"/> (now when null).
/// Session passes the vehicle's entry time at check-out so an overstay still finds the booking.
/// </summary>
public sealed record CheckActiveBookingForCheckInQuery(string PlateNumber, Guid ParkingLotId, DateTime? AtUtc = null, DateTime? UntilUtc = null) : IRequest<ActiveBookingForCheckInDto?>;

public sealed record HasActiveBookingByPlateQuery(string PlateNumber) : IRequest<bool>;

public sealed class GetBookingForGrpcHandler : IRequestHandler<GetBookingForGrpcQuery, BookingForGrpcDto?>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IMonthlySubscriptionRepository? _subscriptionRepository;
    private readonly IReservationExtensionRepository? _extensionRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetBookingForGrpcHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="subscriptionRepository">Optional monthly subscription repository.</param>
    /// <param name="extensionRepository">Optional reservation extension repository.</param>
    public GetBookingForGrpcHandler(
        IReservationRepository reservationRepository,
        IMonthlySubscriptionRepository? subscriptionRepository = null,
        IReservationExtensionRepository? extensionRepository = null)
    {
        _reservationRepository = reservationRepository;
        _subscriptionRepository = subscriptionRepository;
        _extensionRepository = extensionRepository;
    }

    /// <summary>
    /// Looks up a reservation, awaiting-payment extension order, or subscription order by ID for gRPC verification.
    /// </summary>
    /// <param name="request">Query containing the ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Booking, extension order, or subscription order details, or null.</returns>
    public async Task<BookingForGrpcDto?> Handle(GetBookingForGrpcQuery request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var entity = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (entity != null)
        {
            var paidExtensionsSum = _extensionRepository != null
                ? await _extensionRepository.GetPaidAmountSumAsync(entity.Id, cancellationToken)
                : 0L;
            var paidWindowEnd = _extensionRepository != null
                ? await _extensionRepository.GetPaidWindowEndAsync(entity.Id, cancellationToken)
                : null;
            var extensionIds = _extensionRepository != null
                ? await _extensionRepository.GetIdsByReservationAsync(entity.Id, cancellationToken)
                : null;

            return new BookingForGrpcDto(
                entity.Id,
                entity.ReservationCode,
                entity.UserId,
                entity.ParkingLotId,
                entity.SlotId,
                entity.SlotCode,
                entity.PlateNumber,
                entity.Status.ToString(),
                entity.TotalAmount + paidExtensionsSum,
                entity.IsHoldExpired(now),
                entity.HoldExpiresAt,
                entity.StartTime,
                entity.EndTime,
                entity.CancelledAt,
                entity.CancellationRefundPercent,
                "Reservation",
                entity.ConfirmedPaymentTransactionId,
                entity.BookingType.ToString(),
                PaidEndTime: paidWindowEnd,
                ExtensionIds: extensionIds);
        }

        if (_extensionRepository != null)
        {
            var extension = await _extensionRepository.GetByIdWithReservationAsync(request.ReservationId, cancellationToken);
            // Only payable while the stay is live: after check-out, cancel or expiry the gate or refund already settled it.
            if (extension != null && extension.Status == ReservationExtensionStatus.AwaitingPayment && extension.Reservation != null &&
                extension.Reservation.Status == ReservationStatus.Confirmed)
            {
                return new BookingForGrpcDto(
                    extension.Id,
                    extension.Reservation.ReservationCode,
                    extension.UserId,
                    extension.Reservation.ParkingLotId,
                    extension.Reservation.SlotId,
                    extension.Reservation.SlotCode,
                    extension.Reservation.PlateNumber,
                    extension.Status.ToString(),
                    extension.AmountVnd,
                    IsHoldExpired: false,
                    HoldExpiresAt: extension.NewEndTime,
                    StartTime: extension.OldEndTime,
                    EndTime: extension.NewEndTime,
                    CancelledAt: null,
                    CancellationRefundPercent: null,
                    OrderKind: "ReservationExtension",
                    ConfirmedPaymentTransactionId: null,
                    BookingType: "Hourly",
                    IsExtensionOrder: true,
                    ExtensionAmount: extension.AmountVnd);
            }
        }

        if (_subscriptionRepository == null)
        {
            return null;
        }

        var order = await _subscriptionRepository.GetOrderByIdAsync(request.ReservationId, cancellationToken);
        if (order != null)
        {
            var sub = order.MonthlySubscription;
            string effectiveStatus;
            DateTime? cancelledAt = null;
            int? cancellationRefundPercent = null;

            if (sub.Status == SubscriptionStatus.Cancelled)
            {
                effectiveStatus = "Cancelled";
                cancelledAt = sub.CancelledAt;
                cancellationRefundPercent = order.Status == SubscriptionOrderStatus.Paid
                    ? sub.CancellationRefundPercent
                    : 100;
            }
            else if (order.Status == SubscriptionOrderStatus.Paid)
            {
                effectiveStatus = "Confirmed";
            }
            else if (order.Status == SubscriptionOrderStatus.Cancelled)
            {
                effectiveStatus = "Cancelled";
                cancelledAt = order.UpdatedAt ?? sub.CancelledAt;
                cancellationRefundPercent = 100;
            }
            else if (order.Status == SubscriptionOrderStatus.Expired)
            {
                effectiveStatus = "Expired";
            }
            else if (order.Status == SubscriptionOrderStatus.Failed)
            {
                effectiveStatus = "Cancelled";
                cancelledAt = order.UpdatedAt;
                cancellationRefundPercent = 100;
            }
            else
            {
                effectiveStatus = order.Status.ToString();
            }

            return new BookingForGrpcDto(
                order.Id,
                order.OrderCode,
                sub.UserId,
                sub.ParkingLotId,
                sub.SlotId ?? Guid.Empty,
                sub.SlotCode ?? string.Empty,
                sub.PlateNumber,
                effectiveStatus,
                order.Amount,
                order.IsHoldExpired(now),
                order.HoldExpiresAt,
                sub.StartDate,
                order.NewEndDate,
                cancelledAt,
                cancellationRefundPercent,
                "SubscriptionOrder",
                order.PaymentTransactionId,
                "Monthly");
        }

        var subscription = await _subscriptionRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (subscription == null)
        {
            return null;
        }

        return new BookingForGrpcDto(
            subscription.Id,
            subscription.SubscriptionCode,
            subscription.UserId,
            subscription.ParkingLotId,
            subscription.SlotId ?? Guid.Empty,
            subscription.SlotCode ?? string.Empty,
            subscription.PlateNumber,
            subscription.Status.ToString(),
            subscription.TotalAmount,
            subscription.HoldExpiresAt <= now,
            subscription.HoldExpiresAt,
            subscription.StartDate,
            subscription.EndDate,
            subscription.CancelledAt,
            null,
            "MonthlySubscription",
            null,
            "Monthly");
    }
}

public sealed class CheckActiveBookingForCheckInHandler : IRequestHandler<CheckActiveBookingForCheckInQuery, ActiveBookingForCheckInDto?>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IMonthlySubscriptionRepository? _subscriptionRepository;
    private readonly IReservationExtensionRepository? _extensionRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="CheckActiveBookingForCheckInHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="subscriptionRepository">Optional monthly subscription repository.</param>
    /// <param name="extensionRepository">Optional reservation extension repository.</param>
    public CheckActiveBookingForCheckInHandler(
        IReservationRepository reservationRepository,
        IMonthlySubscriptionRepository? subscriptionRepository = null,
        IReservationExtensionRepository? extensionRepository = null)
    {
        _reservationRepository = reservationRepository;
        _subscriptionRepository = subscriptionRepository;
        _extensionRepository = extensionRepository;
    }

    /// <summary>
    /// Looks up the active confirmed reservation or monthly subscription matching a vehicle plate at a parking lot.
    /// </summary>
    /// <param name="request">Query containing the plate number, lot identifier, and optional lookup timestamp.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active booking or subscription details including booking type, or null if none exists.</returns>
    public async Task<ActiveBookingForCheckInDto?> Handle(CheckActiveBookingForCheckInQuery request, CancellationToken cancellationToken)
    {
        var atUtc = request.AtUtc ?? DateTime.UtcNow;
        var booking = await _reservationRepository.GetActiveConfirmedForPlateAsync(
            request.PlateNumber,
            request.ParkingLotId,
            atUtc,
            cancellationToken);

        if (booking != null)
        {
            return await ToDtoAsync(booking, cancellationToken);
        }

        var subscription = _subscriptionRepository == null
            ? null
            : await _subscriptionRepository.GetActiveForPlateAtLotAsync(
                request.PlateNumber,
                request.ParkingLotId,
                atUtc,
                cancellationToken);

        if (subscription == null)
        {
            // Asked only after the monthly pass: a pass in force keeps the stay free, so a later hourly booking must not be charged against it.
            if (request.UntilUtc is { } untilUtc && untilUtc > atUtc &&
                await _reservationRepository.GetConfirmedOverlappingForPlateAsync(
                    request.PlateNumber, request.ParkingLotId, atUtc, untilUtc, cancellationToken) is { } overlapping)
            {
                return await ToDtoAsync(overlapping, cancellationToken);
            }

            return null;
        }

        return new ActiveBookingForCheckInDto(
            subscription.Id,
            subscription.SlotId ?? Guid.Empty,
            subscription.SlotCode ?? string.Empty,
            subscription.UserId,
            subscription.StartDate,
            subscription.EndDate,
            subscription.TotalAmount,
            subscription.SubscriptionCode,
            "Monthly",
            // A pass has no locked peak price; the time after it ends is billed like any stay of today
            SegmentedPricing: true);
    }

    /// <summary>Maps a reservation to the check-in lookup result including paid extension prepayments.</summary>
    /// <param name="booking">The confirmed reservation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The lookup result.</returns>
    private async Task<ActiveBookingForCheckInDto> ToDtoAsync(Reservation booking, CancellationToken cancellationToken)
    {
        var paidExtensionsSum = _extensionRepository != null
            ? await _extensionRepository.GetPaidAmountSumAsync(booking.Id, cancellationToken)
            : 0L;
        var paidWindowEnd = _extensionRepository != null
            ? await _extensionRepository.GetPaidWindowEndAsync(booking.Id, cancellationToken)
            : null;

        return new ActiveBookingForCheckInDto(
            booking.Id,
            booking.SlotId,
            booking.SlotCode,
            booking.UserId,
            booking.StartTime,
            booking.EndTime,
            (booking.OriginalAmount ?? booking.TotalAmount) + paidExtensionsSum,
            booking.ReservationCode,
            booking.BookingType.ToString(),
            booking.IsSegmentedPriced,
            paidWindowEnd);
    }
}

public sealed class HasActiveBookingByPlateHandler : IRequestHandler<HasActiveBookingByPlateQuery, bool>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IMonthlySubscriptionRepository? _subscriptionRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="HasActiveBookingByPlateHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="subscriptionRepository">Optional monthly subscription repository.</param>
    public HasActiveBookingByPlateHandler(
        IReservationRepository reservationRepository,
        IMonthlySubscriptionRepository? subscriptionRepository = null)
    {
        _reservationRepository = reservationRepository;
        _subscriptionRepository = subscriptionRepository;
    }

    /// <summary>
    /// Checks whether a vehicle plate has an active reservation or monthly subscription.
    /// </summary>
    /// <param name="request">Query containing the plate number.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if active booking or subscription exists.</returns>
    public async Task<bool> Handle(HasActiveBookingByPlateQuery request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        if (await _reservationRepository.HasActiveReservationForPlateAsync(request.PlateNumber, now, cancellationToken))
        {
            return true;
        }

        return _subscriptionRepository != null &&
               await _subscriptionRepository.HasActiveSubscriptionForPlateAsync(request.PlateNumber, now, cancellationToken);
    }
}

/// <summary>Snapshot item of a live reservation bound to a slot in a parking lot.</summary>
/// <param name="SlotId">The parking slot ID.</param>
/// <param name="Status">Reservation status name (e.g. Confirmed or Pending).</param>
/// <param name="StartTimeUtc">Reservation start time in UTC.</param>
/// <param name="EndTimeUtc">Reservation end time in UTC.</param>
/// <param name="HoldExpiresAtUtc">Hold expiration timestamp in UTC.</param>
public sealed record LiveSlotBookingGrpcDto(
    Guid SlotId,
    string Status,
    DateTime StartTimeUtc,
    DateTime EndTimeUtc,
    DateTime HoldExpiresAtUtc);

/// <summary>Query to fetch live Confirmed and unexpired Pending slot bookings for a parking lot.</summary>
/// <param name="ParkingLotId">Target parking lot ID.</param>
/// <param name="AsOfUtc">Evaluation UTC timestamp.</param>
public sealed record GetLotLiveSlotBookingsForGrpcQuery(
    Guid ParkingLotId,
    DateTime AsOfUtc) : IRequest<IReadOnlyList<LiveSlotBookingGrpcDto>>;

/// <summary>Handles <see cref="GetLotLiveSlotBookingsForGrpcQuery"/> for gRPC dashboard reconciliation.</summary>
public sealed class GetLotLiveSlotBookingsForGrpcHandler
    : IRequestHandler<GetLotLiveSlotBookingsForGrpcQuery, IReadOnlyList<LiveSlotBookingGrpcDto>>
{
    private readonly IReservationRepository _reservationRepository;

    /// <summary>Initializes a new instance of <see cref="GetLotLiveSlotBookingsForGrpcHandler"/>.</summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    public GetLotLiveSlotBookingsForGrpcHandler(IReservationRepository reservationRepository)
    {
        _reservationRepository = reservationRepository;
    }

    /// <summary>Returns live slot-bound bookings for the specified parking lot.</summary>
    /// <param name="request">Query containing lot ID and evaluation UTC time.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of live slot booking snapshots.</returns>
    public async Task<IReadOnlyList<LiveSlotBookingGrpcDto>> Handle(
        GetLotLiveSlotBookingsForGrpcQuery request,
        CancellationToken cancellationToken)
    {
        var bookings = await _reservationRepository.GetLiveSlotBookingsByLotAsync(
            request.ParkingLotId,
            request.AsOfUtc,
            cancellationToken);

        return bookings
            .Select(r => new LiveSlotBookingGrpcDto(
                r.SlotId,
                r.Status.ToString(),
                DateTime.SpecifyKind(r.StartTime, DateTimeKind.Utc),
                DateTime.SpecifyKind(r.EndTime, DateTimeKind.Utc),
                DateTime.SpecifyKind(r.HoldExpiresAt, DateTimeKind.Utc)))
            .ToList();
    }
}

/// <summary>Order reference item owned by a parking lot with vehicle and transaction classification metadata.</summary>
/// <param name="ReferenceId">Reservation, subscription, or subscription-order ID.</param>
/// <param name="PlateNumber">Registered vehicle license plate.</param>
/// <param name="VehicleType">Vehicle category or engine type code.</param>
/// <param name="TransactionType">Classified transaction type (e.g. HourlyBooking, MonthlyBooking, MonthlySubscription, MonthlyRenewal).</param>
public sealed record LotOrderReferenceGrpcDto(
    string ReferenceId,
    string PlateNumber,
    string VehicleType,
    string TransactionType);

/// <summary>Query to fetch all booking, subscription, and order references owned by a parking lot.</summary>
/// <param name="ParkingLotId">Target parking lot ID.</param>
public sealed record GetLotOrderReferencesForGrpcQuery(Guid ParkingLotId) : IRequest<IReadOnlyList<LotOrderReferenceGrpcDto>>;

/// <summary>Handles <see cref="GetLotOrderReferencesForGrpcQuery"/> for payment revenue attribution.</summary>
public sealed class GetLotOrderReferencesForGrpcHandler
    : IRequestHandler<GetLotOrderReferencesForGrpcQuery, IReadOnlyList<LotOrderReferenceGrpcDto>>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IMonthlySubscriptionRepository? _subscriptionRepository;

    /// <summary>Initializes a new instance of <see cref="GetLotOrderReferencesForGrpcHandler"/>.</summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="subscriptionRepository">Optional monthly subscription repository.</param>
    public GetLotOrderReferencesForGrpcHandler(
        IReservationRepository reservationRepository,
        IMonthlySubscriptionRepository? subscriptionRepository = null)
    {
        _reservationRepository = reservationRepository;
        _subscriptionRepository = subscriptionRepository;
    }

    /// <summary>Collects distinct order reference items (reservations, subscriptions, subscription orders) for a lot.</summary>
    /// <param name="request">Query containing the target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Distinct <see cref="LotOrderReferenceGrpcDto"/> items.</returns>
    public async Task<IReadOnlyList<LotOrderReferenceGrpcDto>> Handle(
        GetLotOrderReferencesForGrpcQuery request,
        CancellationToken cancellationToken)
    {
        var reservations = await _reservationRepository.GetReservationReferenceMetadataByLotAsync(
            request.ParkingLotId,
            cancellationToken);

        var itemsById = new Dictionary<string, LotOrderReferenceGrpcDto>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in reservations)
        {
            var id = r.Id.ToString();
            var txType = r.BookingType == BookingType.Monthly ? "MonthlyBooking" : "HourlyBooking";
            itemsById[id] = new LotOrderReferenceGrpcDto(id, r.PlateNumber ?? string.Empty, r.VehicleType ?? string.Empty, txType);
        }

        if (_subscriptionRepository != null)
        {
            var subscriptionRefs = await _subscriptionRepository.GetLotOrderReferenceMetadataAsync(
                request.ParkingLotId,
                cancellationToken);

            foreach (var s in subscriptionRefs)
            {
                var id = s.ReferenceId.ToString();
                var txType = s.OrderType == SubscriptionOrderType.Renewal ? "MonthlyRenewal" : "MonthlySubscription";
                itemsById[id] = new LotOrderReferenceGrpcDto(id, s.PlateNumber ?? string.Empty, s.VehicleType ?? string.Empty, txType);
            }
        }

        return itemsById.Values.ToList();
    }
}

