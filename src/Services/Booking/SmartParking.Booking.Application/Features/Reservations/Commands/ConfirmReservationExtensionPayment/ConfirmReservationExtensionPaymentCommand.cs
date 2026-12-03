using FluentValidation;
using MediatR;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Services;
using SmartParking.Booking.Application.DTOs;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservationExtensionPayment;

/// <summary>
/// Confirms payment for an awaiting-payment reservation extension via the public REST endpoint.
/// </summary>
/// <param name="ReservationId">Parent reservation identifier.</param>
/// <param name="ExtensionId">Extension identifier.</param>
/// <param name="UserId">Authenticated caller user identifier.</param>
public sealed record ConfirmReservationExtensionPaymentCommand(
    Guid ReservationId,
    Guid ExtensionId,
    Guid UserId) : IRequest<ReservationExtensionDto>;

/// <summary>
/// Validator for <see cref="ConfirmReservationExtensionPaymentCommand"/>.
/// </summary>
public class ConfirmReservationExtensionPaymentCommandValidator : AbstractValidator<ConfirmReservationExtensionPaymentCommand>
{
    /// <summary>
    /// Initializes validation rules for extension payment confirmation.
    /// </summary>
    public ConfirmReservationExtensionPaymentCommandValidator()
    {
        RuleFor(x => x.ReservationId)
            .NotEmpty().WithMessage("ID đặt chỗ không được để trống.");

        RuleFor(x => x.ExtensionId)
            .NotEmpty().WithMessage("ID yêu cầu gia hạn không được để trống.");

        RuleFor(x => x.UserId)
            .NotEmpty().WithMessage("ID người dùng không được để trống.");
    }
}

/// <summary>
/// Handles confirming a reservation extension after verifying completed <c>BookingExtension</c> payment evidence.
/// </summary>
public class ConfirmReservationExtensionPaymentCommandHandler : IRequestHandler<ConfirmReservationExtensionPaymentCommand, ReservationExtensionDto>
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IReservationExtensionRepository _extensionRepository;
    private readonly IPaymentStatusClient _payments;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="ConfirmReservationExtensionPaymentCommandHandler"/>.
    /// </summary>
    /// <param name="reservationRepository">Reservation repository.</param>
    /// <param name="extensionRepository">Reservation extension repository.</param>
    /// <param name="payments">Payment Service client.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="timeProvider">Optional clock provider; defaults to <see cref="TimeProvider.System"/>.</param>
    public ConfirmReservationExtensionPaymentCommandHandler(
        IReservationRepository reservationRepository,
        IReservationExtensionRepository extensionRepository,
        IPaymentStatusClient payments,
        IUnitOfWork unitOfWork,
        TimeProvider? timeProvider = null)
    {
        _reservationRepository = reservationRepository;
        _extensionRepository = extensionRepository;
        _payments = payments;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Verifies payment evidence from Payment Service and marks the extension as <see cref="ReservationExtensionStatus.Paid"/> idempotently.
    /// </summary>
    /// <param name="request">The confirmation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="ReservationExtensionDto"/>.</returns>
    public async Task<ReservationExtensionDto> Handle(ConfirmReservationExtensionPaymentCommand request, CancellationToken cancellationToken)
    {
        var reservation = await _reservationRepository.GetByIdAsync(request.ReservationId, cancellationToken);
        if (reservation == null || reservation.UserId != request.UserId)
        {
            throw new NotFoundException(ErrorCodes.MSG_RESERVATION_NOT_FOUND, ErrorCodes.CODE_NOT_FOUND);
        }

        var extension = await _extensionRepository.GetByIdAsync(request.ExtensionId, cancellationToken);
        if (extension == null || extension.ReservationId != reservation.Id || extension.UserId != request.UserId)
        {
            throw new NotFoundException(ErrorCodes.MSG_EXTENSION_NOT_FOUND, ErrorCodes.CODE_EXTENSION_NOT_FOUND);
        }

        if (extension.Status == ReservationExtensionStatus.Paid)
        {
            return ReservationExtensionDto.FromEntity(extension);
        }

        if (extension.Status != ReservationExtensionStatus.AwaitingPayment)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_EXTENSION_NOT_AWAITING_PAYMENT, ErrorCodes.CODE_EXTENSION_NOT_AWAITING_PAYMENT);
        }

        var payment = await _payments.GetPaymentEvidenceAsync(
            extension.Id,
            "BookingExtension",
            paymentTransactionId: null,
            cancellationToken);

        var verifiedPaymentId = PaymentEvidenceVerifier.VerifyCompletedPayment(
            payment,
            extension.AmountVnd,
            "BookingExtension");

        var paidAtUtc = payment?.PaidAt ?? _timeProvider.GetUtcNow().UtcDateTime;
        extension.MarkAsPaid(verifiedPaymentId, paidAtUtc);
        _extensionRepository.Update(extension);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ReservationExtensionDto.FromEntity(extension);
    }
}

/// <summary>
/// Internal gRPC command invoked by Payment Service to mark an extension order as Paid.
/// </summary>
/// <param name="ExtensionId">Extension identifier.</param>
/// <param name="PaidAmount">Optional paid amount in VND verified against the extension amount.</param>
/// <param name="PaymentTransactionId">Optional payment transaction ID for verification and idempotency.</param>
public sealed record ConfirmReservationExtensionByGrpcCommand(
    Guid ExtensionId,
    long? PaidAmount = null,
    Guid? PaymentTransactionId = null) : IRequest<ReservationExtensionDto>;

/// <summary>
/// Handles internal gRPC confirmation of a reservation extension payment from Payment Service.
/// </summary>
public class ConfirmReservationExtensionByGrpcCommandHandler : IRequestHandler<ConfirmReservationExtensionByGrpcCommand, ReservationExtensionDto>
{
    private readonly IReservationExtensionRepository _extensionRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPaymentStatusClient? _payments;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of <see cref="ConfirmReservationExtensionByGrpcCommandHandler"/>.
    /// </summary>
    /// <param name="extensionRepository">Reservation extension repository.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="payments">Optional Payment Service client for verifying recorded payment evidence.</param>
    /// <param name="timeProvider">Optional clock provider; defaults to <see cref="TimeProvider.System"/>.</param>
    public ConfirmReservationExtensionByGrpcCommandHandler(
        IReservationExtensionRepository extensionRepository,
        IUnitOfWork unitOfWork,
        IPaymentStatusClient? payments = null,
        TimeProvider? timeProvider = null)
    {
        _extensionRepository = extensionRepository;
        _unitOfWork = unitOfWork;
        _payments = payments;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Marks the extension as Paid idempotently after validating amount and optional Payment Service evidence.
    /// </summary>
    /// <param name="request">The gRPC confirmation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="ReservationExtensionDto"/>.</returns>
    public async Task<ReservationExtensionDto> Handle(ConfirmReservationExtensionByGrpcCommand request, CancellationToken cancellationToken)
    {
        var extension = await _extensionRepository.GetByIdAsync(request.ExtensionId, cancellationToken);
        if (extension == null)
        {
            throw new NotFoundException(ErrorCodes.MSG_EXTENSION_NOT_FOUND, ErrorCodes.CODE_EXTENSION_NOT_FOUND);
        }

        if (extension.Status == ReservationExtensionStatus.Paid)
        {
            if (request.PaymentTransactionId.HasValue &&
                extension.PaymentTransactionId.HasValue &&
                extension.PaymentTransactionId.Value != request.PaymentTransactionId.Value)
            {
                throw new BusinessRuleException(ErrorCodes.MSG_EXTENSION_NOT_AWAITING_PAYMENT, ErrorCodes.CODE_EXTENSION_NOT_AWAITING_PAYMENT);
            }

            return ReservationExtensionDto.FromEntity(extension);
        }

        if (extension.Status != ReservationExtensionStatus.AwaitingPayment)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_EXTENSION_NOT_AWAITING_PAYMENT, ErrorCodes.CODE_EXTENSION_NOT_AWAITING_PAYMENT);
        }

        if (request.PaidAmount.HasValue && request.PaidAmount.Value != extension.AmountVnd)
        {
            throw new BusinessRuleException(ErrorCodes.MSG_PAYMENT_AMOUNT_MISMATCH, ErrorCodes.CODE_PAYMENT_AMOUNT_MISMATCH);
        }

        var verifiedPaymentId = request.PaymentTransactionId;
        DateTime? paidAtUtc = null;
        if (_payments != null)
        {
            var evidence = await _payments.GetPaymentEvidenceAsync(
                extension.Id,
                "BookingExtension",
                request.PaymentTransactionId,
                cancellationToken);

            verifiedPaymentId = PaymentEvidenceVerifier.VerifyCompletedPayment(
                evidence,
                extension.AmountVnd,
                "BookingExtension",
                request.PaymentTransactionId);
            paidAtUtc = evidence?.PaidAt;
        }

        extension.MarkAsPaid(verifiedPaymentId, paidAtUtc ?? _timeProvider.GetUtcNow().UtcDateTime);
        _extensionRepository.Update(extension);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ReservationExtensionDto.FromEntity(extension);
    }
}
