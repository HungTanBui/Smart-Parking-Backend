using FluentValidation;
using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Time;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Application.Features.Reservations.Queries.GetReservationExtensionQuote;

/// <summary>
/// Query to calculate the incremental fee and slot availability for extending an hourly reservation.
/// </summary>
/// <param name="ReservationId">Target reservation identifier.</param>
/// <param name="UserId">Authenticated caller user identifier (must own the reservation).</param>
/// <param name="NewEndTime">Requested new end time (UTC).</param>
public sealed record GetReservationExtensionQuoteQuery(
    Guid ReservationId,
    Guid UserId,
    DateTime NewEndTime) : IRequest<ReservationExtensionQuoteDto>;

/// <summary>
/// Validator for <see cref="GetReservationExtensionQuoteQuery"/>.
/// </summary>
public class GetReservationExtensionQuoteQueryValidator : AbstractValidator<GetReservationExtensionQuoteQuery>
{
    /// <summary>
    /// Initializes validation rules for extension quote requests.
    /// </summary>
    public GetReservationExtensionQuoteQueryValidator()
    {
        RuleFor(x => x.ReservationId)
            .NotEmpty().WithMessage("ID đặt chỗ không được để trống.");

        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("ID người dùng không được để trống.");

        RuleFor(x => x.NewEndTime)
            .NotEqual(default(DateTime)).WithMessage("Thời gian kết thúc mới không hợp lệ.");
    }
}

/// <summary>
/// Handles extension price calculation and slot availability checks for an hourly reservation.
/// </summary>
public class GetReservationExtensionQuoteQueryHandler : IRequestHandler<GetReservationExtensionQuoteQuery, ReservationExtensionQuoteDto>
{
    private const int MinExtensionMinutes = 15;

    private readonly IReservationRepository _reservationRepository;
    private readonly IReservationExtensionRepository _extensionRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly IMonthlySubscriptionRepository? _subscriptionRepository;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="GetReservationExtensionQuoteQueryHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="extensionRepository">Reservation extension repository.</param>
    /// <param name="parkingSlotGateway">Parking lot pricing gateway.</param>
    /// <param name="subscriptionRepository">Optional monthly subscription repository for fixed-slot checks.</param>
    /// <param name="timeProvider">Optional clock provider; defaults to <see cref="TimeProvider.System"/>.</param>
    public GetReservationExtensionQuoteQueryHandler(
        IReservationRepository reservationRepository,
        IReservationExtensionRepository extensionRepository,
        IParkingSlotGateway parkingSlotGateway,
        IMonthlySubscriptionRepository? subscriptionRepository = null,
        TimeProvider? timeProvider = null)
    {
        _reservationRepository = reservationRepository;
        _extensionRepository = extensionRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _subscriptionRepository = subscriptionRepository;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Computes the incremental extension fee (<c>quote(StartTime -&gt; NewEnd) - quote(StartTime -&gt; OldEnd)</c>)
    /// and reports whether the extension can currently proceed.
    /// </summary>
    /// <param name="request">The extension quote query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Extension quote DTO.</returns>
    public async Task<ReservationExtensionQuoteDto> Handle(GetReservationExtensionQuoteQuery request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null || reservation.UserId != request.UserId)
        {
            throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
        }

        var newEndUtc = ReservationTime.ToUtc(request.NewEndTime);
        var currentEndUtc = ReservationTime.ToUtc(reservation.EndTime);
        var startUtc = ReservationTime.ToUtc(reservation.StartTime);
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var extraMinutes = newEndUtc > currentEndUtc
            ? (int)Math.Ceiling((newEndUtc - currentEndUtc).TotalMinutes)
            : 0;

        if (reservation.BookingType != BookingType.Hourly)
        {
            return Unavailable(reservation.Id, currentEndUtc, newEndUtc, extraMinutes, 0, ErrorCodes.MSG_EXTENSION_HOURLY_ONLY);
        }

        if (reservation.Status != ReservationStatus.Confirmed)
        {
            return Unavailable(reservation.Id, currentEndUtc, newEndUtc, extraMinutes, 0, ErrorCodes.MSG_EXTENSION_NOT_CONFIRMED);
        }

        if (now >= currentEndUtc)
        {
            return Unavailable(reservation.Id, currentEndUtc, newEndUtc, extraMinutes, 0, ErrorCodes.MSG_EXTENSION_RESERVATION_ENDED);
        }

        if (newEndUtc <= currentEndUtc)
        {
            return Unavailable(reservation.Id, currentEndUtc, newEndUtc, 0, 0, ErrorCodes.MSG_EXTENSION_NEW_END_NOT_LATER);
        }

        if (newEndUtc - currentEndUtc < TimeSpan.FromMinutes(MinExtensionMinutes))
        {
            return Unavailable(reservation.Id, currentEndUtc, newEndUtc, extraMinutes, 0, ErrorCodes.MSG_EXTENSION_MIN_DURATION);
        }

        if (newEndUtc - startUtc > TimeSpan.FromHours(Reservation.MaxHourlyDurationHours))
        {
            return Unavailable(reservation.Id, currentEndUtc, newEndUtc, extraMinutes, 0, ErrorCodes.MSG_EXTENSION_MAX_DURATION_EXCEEDED);
        }

        var terms = await _parkingSlotGateway.GetLotPricingAsync(reservation.ParkingLotId, cancellationToken);
        var oldFee = ReservationFeeCalculator.CalculateDetailed(startUtc, currentEndUtc, terms);
        var newFee = ReservationFeeCalculator.CalculateDetailed(startUtc, newEndUtc, terms);
        var amountVnd = Math.Max(0L, newFee.Total - oldFee.Total);

        if (await _extensionRepository.HasAwaitingPaymentAsync(reservation.Id, cancellationToken))
        {
            return Unavailable(reservation.Id, currentEndUtc, newEndUtc, extraMinutes, amountVnd, ErrorCodes.MSG_EXTENSION_AWAITING_PAYMENT_EXISTS);
        }

        var hasSlotOverlap = await _reservationRepository.HasOverlappingReservationAsync(
            reservation.SlotId,
            currentEndUtc,
            newEndUtc,
            reservation.Id,
            cancellationToken);

        if (!hasSlotOverlap && _subscriptionRepository != null)
        {
            hasSlotOverlap = await _subscriptionRepository.HasOverlappingFixedSlotAsync(
                reservation.SlotId,
                currentEndUtc,
                newEndUtc,
                excludeSubscriptionId: null,
                cancellationToken);
        }

        if (hasSlotOverlap)
        {
            return Unavailable(reservation.Id, currentEndUtc, newEndUtc, extraMinutes, amountVnd, ErrorCodes.MSG_SLOT_TIME_CONFLICT);
        }

        return new ReservationExtensionQuoteDto(
            reservation.Id,
            currentEndUtc,
            newEndUtc,
            extraMinutes,
            amountVnd,
            Available: true,
            Reason: null);
    }

    private static ReservationExtensionQuoteDto Unavailable(
        Guid reservationId,
        DateTime currentEndTime,
        DateTime newEndTime,
        int extraMinutes,
        long amountVnd,
        string reason) =>
        new(reservationId, currentEndTime, newEndTime, extraMinutes, amountVnd, Available: false, Reason: reason);
}
