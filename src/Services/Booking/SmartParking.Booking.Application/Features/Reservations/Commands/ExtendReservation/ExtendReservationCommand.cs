using System.Globalization;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Time;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Features.Reservations.Common;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.ExtendReservation;

/// <summary>
/// Command to extend a confirmed hourly reservation's end time immediately, choosing either immediate payment or pay-at-exit.
/// </summary>
/// <param name="ReservationId">Target reservation identifier.</param>
/// <param name="UserId">Authenticated caller user identifier (must own the reservation).</param>
/// <param name="NewEndTime">Requested new end time (UTC).</param>
/// <param name="PayNow">True to create an awaiting-payment extension order; false to settle at exit.</param>
public sealed record ExtendReservationCommand(
    Guid ReservationId,
    Guid UserId,
    DateTime NewEndTime,
    bool PayNow) : IRequest<ReservationExtensionDto>;

/// <summary>
/// Validator for <see cref="ExtendReservationCommand"/>.
/// </summary>
public class ExtendReservationCommandValidator : AbstractValidator<ExtendReservationCommand>
{
    /// <summary>
    /// Initializes validation rules for reservation extension commands.
    /// </summary>
    public ExtendReservationCommandValidator()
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
/// Handles extending a confirmed hourly reservation, updating end time immediately, syncing Session best-effort,
/// and notifying the reservation owner.
/// </summary>
public class ExtendReservationCommandHandler : IRequestHandler<ExtendReservationCommand, ReservationExtensionDto>
{
    private const int MinExtensionMinutes = 15;
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    private readonly IReservationRepository _reservationRepository;
    private readonly IReservationExtensionRepository _extensionRepository;
    private readonly IParkingSlotGateway _parkingSlotGateway;
    private readonly ISessionActivityClient _sessionActivity;
    private readonly INotificationSender _notifications;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ExtendReservationCommandHandler> _logger;
    private readonly IMonthlySubscriptionRepository? _subscriptionRepository;
    private readonly TimeProvider _timeProvider;
    private readonly IPaymentStatusClient? _payments;

    /// <summary>
    /// Initializes a new instance of <see cref="ExtendReservationCommandHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="extensionRepository">Reservation extension repository.</param>
    /// <param name="parkingSlotGateway">Parking pricing gateway.</param>
    /// <param name="sessionActivity">Session gRPC client for best-effort end-time sync.</param>
    /// <param name="notifications">Notification sender.</param>
    /// <param name="unitOfWork">Unit of work for persistence.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="subscriptionRepository">Optional monthly subscription repository for fixed-slot overlap checks.</param>
    /// <param name="timeProvider">Optional clock provider; defaults to <see cref="TimeProvider.System"/>.</param>
    public ExtendReservationCommandHandler(
        IReservationRepository reservationRepository,
        IReservationExtensionRepository extensionRepository,
        IParkingSlotGateway parkingSlotGateway,
        ISessionActivityClient sessionActivity,
        INotificationSender notifications,
        IUnitOfWork unitOfWork,
        ILogger<ExtendReservationCommandHandler> logger,
        IMonthlySubscriptionRepository? subscriptionRepository = null,
        TimeProvider? timeProvider = null,
        IPaymentStatusClient? payments = null)
    {
        _reservationRepository = reservationRepository;
        _extensionRepository = extensionRepository;
        _parkingSlotGateway = parkingSlotGateway;
        _sessionActivity = sessionActivity;
        _notifications = notifications;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _subscriptionRepository = subscriptionRepository;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _payments = payments;
    }

    /// <summary>
    /// Validates extension rules, persists the updated reservation end time and extension record,
    /// pushes the new end time to Session (best-effort), and sends an owner notification.
    /// </summary>
    /// <param name="request">The extension command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created <see cref="ReservationExtensionDto"/>.</returns>
    public async Task<ReservationExtensionDto> Handle(ExtendReservationCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null || reservation.UserId != request.UserId)
        {
            throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
        }

        if (reservation.BookingType != BookingType.Hourly)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_EXTENSION_HOURLY_ONLY, ErrorCodes.CODE_EXTENSION_NOT_ALLOWED);
        }

        if (reservation.Status != ReservationStatus.Confirmed)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_EXTENSION_NOT_CONFIRMED, ErrorCodes.CODE_EXTENSION_NOT_ALLOWED);
        }

        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var currentEndUtc = ReservationTime.ToUtc(reservation.EndTime);
        if (now >= currentEndUtc)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_EXTENSION_RESERVATION_ENDED, ErrorCodes.CODE_EXTENSION_RESERVATION_ENDED);
        }

        var newEndUtc = ReservationTime.ToUtc(request.NewEndTime);
        if (newEndUtc <= currentEndUtc)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_EXTENSION_NEW_END_NOT_LATER, ErrorCodes.CODE_EXTENSION_INVALID_TIME);
        }

        if (newEndUtc - currentEndUtc < TimeSpan.FromMinutes(MinExtensionMinutes))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_EXTENSION_MIN_DURATION, ErrorCodes.CODE_EXTENSION_INVALID_TIME);
        }

        var startUtc = ReservationTime.ToUtc(reservation.StartTime);
        if (newEndUtc - startUtc > TimeSpan.FromHours(Reservation.MaxHourlyDurationHours))
        {
            throw new BusinessRuleException(ErrorCodes.MSG_EXTENSION_MAX_DURATION_EXCEEDED, ErrorCodes.CODE_EXTENSION_MAX_DURATION_EXCEEDED);
        }

        // An abandoned pay-now extension would otherwise block every later extension.
        await UnpaidExtensionSettler.SettleAsync(
            _extensionRepository, _payments, reservation.Id, _timeProvider.GetUtcNow().UtcDateTime, cancellationToken);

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
            throw new ConflictException(ErrorCodes.MSG_SLOT_TIME_CONFLICT, ErrorCodes.CODE_SLOT_TIME_CONFLICT);
        }

        var terms = await _parkingSlotGateway.GetLotPricingAsync(reservation.ParkingLotId, cancellationToken);
        var oldFee = ReservationFeeCalculator.CalculateDetailed(startUtc, currentEndUtc, terms);
        var newFee = ReservationFeeCalculator.CalculateDetailed(startUtc, newEndUtc, terms);
        var amountVnd = Math.Max(0L, newFee.Total - oldFee.Total);

        // Apply the new end time immediately in both payment modes so the slot is protected at once.
        reservation.ExtendEndTime(newEndUtc);
        var extension = ReservationExtension.Create(
            reservation.Id,
            reservation.UserId,
            currentEndUtc,
            newEndUtc,
            amountVnd,
            request.PayNow,
            now);

        _reservationRepository.Update(reservation);
        await _extensionRepository.AddAsync(extension, cancellationToken);

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException)
        {
            throw new ConflictException(ErrorCodes.MSG_EXTENSION_AWAITING_PAYMENT_EXISTS, ErrorCodes.CODE_EXTENSION_AWAITING_PAYMENT_EXISTS);
        }

        // Best-effort sync to Session; never fail an already-committed extension if Session is temporarily unreachable.
        try
        {
            await _sessionActivity.UpdateBookedEndTimeAsync(reservation.Id, newEndUtc, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Best-effort Session UpdateBookedEndTime failed for ReservationId={ReservationId}.", reservation.Id);
        }

        var vnEnd = newEndUtc + VietnamOffset;
        var notificationBody = $"Gia hạn đặt chỗ thành công – ô {reservation.SlotCode} tới {vnEnd.ToString("HH:mm dd/MM", CultureInfo.InvariantCulture)} (giờ VN)";

        try
        {
            await _notifications.SendAsync(
                new NotificationMessage(
                    UserId: reservation.UserId,
                    Category: "Booking",
                    Title: "Gia hạn đặt chỗ thành công",
                    Body: notificationBody,
                    LinkUrl: "/history",
                    ReferenceId: reservation.Id.ToString(),
                    DedupKey: $"booking:{reservation.Id}:extend:{extension.Id}",
                    SendEmail: false),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Best-effort extension notification failed for ExtensionId={ExtensionId}.", extension.Id);
        }

        return ReservationExtensionDto.FromEntity(extension);
    }
}
