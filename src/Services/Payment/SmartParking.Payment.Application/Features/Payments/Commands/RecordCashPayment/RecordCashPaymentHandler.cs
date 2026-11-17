using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Commands.RecordCashPayment;

/// <summary>
/// Records cash taken at a lot in the Payment ledger, at most once per order.
/// </summary>
public class RecordCashPaymentHandler : IRequestHandler<RecordCashPaymentCommand, RecordCashPaymentResponseDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IBookingServiceGateway _bookingGateway;
    private readonly IParkingLotGateway _parkingLotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<RecordCashPaymentHandler> _logger;

    /// <summary>
    /// Initializes the handler.
    /// </summary>
    public RecordCashPaymentHandler(
        IPaymentRepository paymentRepository,
        IBookingServiceGateway bookingGateway,
        IParkingLotGateway parkingLotGateway,
        IUnitOfWork unitOfWork,
        ILogger<RecordCashPaymentHandler> logger)
    {
        _paymentRepository = paymentRepository;
        _bookingGateway = bookingGateway;
        _parkingLotGateway = parkingLotGateway;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    /// <summary>
    /// Validates lot access and the order, stores a completed cash payment and, for a booking deposit, confirms the booking.
    /// </summary>
    /// <param name="request">The record-cash command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The recorded payment.</returns>
    public async Task<RecordCashPaymentResponseDto> Handle(RecordCashPaymentCommand request, CancellationToken cancellationToken)
    {
        await EnsureCanRecordAtLotAsync(request, cancellationToken);

        var orderRef = request.OrderReferenceId.Trim();
        Guid? bookingOwner = null;
        Guid bookingId = Guid.Empty;

        if (request.PaymentType == PaymentType.BookingDeposit)
        {
            bookingId = Guid.Parse(orderRef);
            var booking = await _bookingGateway.GetBookingDetailsAsync(bookingId, cancellationToken)
                ?? throw new NotFoundException(PaymentMessages.BookingNotFound, ErrorCodes.CODE_BOOKING_NOT_FOUND);

            if (BookingDepositRefunds.HoldsDeposit(booking.Status))
            {
                throw new ConflictException(PaymentMessages.BookingAlreadyPaid, ErrorCodes.CODE_BOOKING_ALREADY_PAID);
            }

            if (!booking.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase))
            {
                throw new ConflictException(PaymentMessages.BookingNotPayable, ErrorCodes.CODE_BOOKING_NOT_PAYABLE);
            }

            if (booking.IsHoldExpired || booking.HoldExpiresAt <= DateTime.UtcNow)
            {
                throw new BadRequestException(PaymentMessages.BookingExpired, ErrorCodes.CODE_BOOKING_EXPIRED);
            }

            if (booking.ParkingLotId != request.LotId)
            {
                throw new BadRequestException(PaymentMessages.CashLotMismatch, ErrorCodes.CODE_CASH_LOT_MISMATCH);
            }

            if (request.Amount != booking.TotalAmount)
            {
                throw new BadRequestException(PaymentMessages.BookingAmountMismatch, ErrorCodes.CODE_PAYMENT_AMOUNT_INVALID);
            }

            bookingOwner = booking.UserId == Guid.Empty ? null : booking.UserId;
        }

        await EnsureNotPaidAsync(request, orderRef, cancellationToken);

        var now = DateTime.UtcNow;
        var txnRef = "CASH_" + now.ToString("yyyyMMddHHmmss") + "_" + Random.Shared.Next(1000, 9999);
        var info = $"Thu tiền mặt tại bãi {request.LotId} bởi {request.StaffUserId}";
        if (!string.IsNullOrWhiteSpace(request.Note))
        {
            info += $": {request.Note.Trim()}";
        }

        var payment = PaymentTransaction.Create(
            transactionReference: txnRef,
            amount: request.Amount,
            orderInfo: info.Length > 255 ? info[..255] : info,
            paymentMethod: PaymentMethod.Cash,
            paymentType: request.PaymentType,
            orderReferenceId: orderRef,
            userId: bookingOwner);

        payment.MarkAsCompleted(
            vnpayTransactionNo: txnRef,
            bankCode: "CASH",
            bankTranNo: null,
            cardType: "CASH_COUNTER",
            responseCode: "00",
            payDate: now);

        await _paymentRepository.AddAsync(payment, cancellationToken);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            // The filtered unique index rejects a concurrent second cash payment; report it as "already paid".
            _logger.LogWarning(ex, "Saving cash payment for {OrderReferenceId} failed; checking for a concurrent payment.", orderRef);
            await EnsureNotPaidAsync(request, orderRef, cancellationToken);
            throw;
        }

        if (request.PaymentType == PaymentType.BookingDeposit)
        {
            // Mirrors the wallet flow: the ledger row is saved first, then Booking is told; a failed confirm voids the cash row.
            bool confirmed;
            try
            {
                confirmed = await _bookingGateway.ConfirmBookingAsync(bookingId, payment.Id, (long)request.Amount, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Confirming booking {BookingId} after cash payment failed.", bookingId);
                confirmed = false;
            }

            if (!confirmed)
            {
                payment.MarkAsFailed("Không thể xác nhận lượt đặt chỗ với dịch vụ Booking sau khi ghi nhận tiền mặt.");
                _paymentRepository.Update(payment);
                await _unitOfWork.SaveChangesAsync(cancellationToken);

                throw new BadRequestException(PaymentMessages.BookingConfirmFailed, ErrorCodes.CODE_BOOKING_CONFIRM_FAILED);
            }
        }

        _logger.LogInformation(
            "Cash payment {PaymentId} of {Amount} VND recorded for {PaymentType} {OrderReferenceId} at lot {LotId} by {StaffId}.",
            payment.Id, request.Amount, request.PaymentType, orderRef, request.LotId, request.StaffUserId);

        return new RecordCashPaymentResponseDto(
            payment.Id, payment.TransactionReference, orderRef, payment.PaymentType,
            payment.Amount, "Completed", now, request.StaffUserId);
    }

    private async Task EnsureCanRecordAtLotAsync(RecordCashPaymentCommand request, CancellationToken cancellationToken)
    {
        var allowed = request.IsAdmin
            || (request.IsManager
                && await _parkingLotGateway.GetLotManagerIdAsync(request.LotId, cancellationToken) == request.StaffUserId)
            || (request.IsStaff
                && await _parkingLotGateway.IsStaffOnDutyAsync(request.StaffUserId, request.LotId, cancellationToken));

        if (!allowed)
        {
            throw new ForbiddenException(PaymentMessages.CashLotForbidden, ErrorCodes.CODE_CASH_LOT_FORBIDDEN);
        }
    }

    private async Task EnsureNotPaidAsync(RecordCashPaymentCommand request, string orderRef, CancellationToken cancellationToken)
    {
        var paid = await _paymentRepository.GetCompletedByOrderReferenceIdAsync(orderRef, request.PaymentType, cancellationToken);
        if (paid is { Count: > 0 })
        {
            throw request.PaymentType == PaymentType.BookingDeposit
                ? new ConflictException(PaymentMessages.BookingAlreadyPaid, ErrorCodes.CODE_BOOKING_ALREADY_PAID)
                : new ConflictException(PaymentMessages.SessionAlreadyPaid, ErrorCodes.CODE_SESSION_ALREADY_PAID);
        }
    }
}
