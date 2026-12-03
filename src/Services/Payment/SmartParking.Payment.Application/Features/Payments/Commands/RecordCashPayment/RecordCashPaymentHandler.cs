using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Payment.Application.Features.Payments.Commands.RecordCashPayment;

/// <summary>
/// Records cash taken at a lot in the Payment ledger, at most once per order.
/// </summary>
public class RecordCashPaymentHandler : IRequestHandler<RecordCashPaymentCommand, RecordCashPaymentResponseDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IBookingServiceGateway _bookingGateway;
    private readonly IParkingLotGateway _parkingLotGateway;
    private readonly ISessionGateway _sessionGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISender? _sender;
    private readonly ILoyaltyAwardService? _loyaltyAwardService;
    private readonly IAuditTrail? _auditTrail;
    private readonly INotificationSender? _notificationSender;
    private readonly ILogger<RecordCashPaymentHandler> _logger;

    /// <summary>
    /// Initializes the handler.
    /// </summary>
    public RecordCashPaymentHandler(
        IPaymentRepository paymentRepository,
        IBookingServiceGateway bookingGateway,
        IParkingLotGateway parkingLotGateway,
        ISessionGateway sessionGateway,
        IUnitOfWork unitOfWork,
        ILogger<RecordCashPaymentHandler> logger,
        ISender? sender = null,
        ILoyaltyAwardService? loyaltyAwardService = null,
        IAuditTrail? auditTrail = null,
        INotificationSender? notificationSender = null)
    {
        _paymentRepository = paymentRepository;
        _bookingGateway = bookingGateway;
        _parkingLotGateway = parkingLotGateway;
        _sessionGateway = sessionGateway;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _sender = sender;
        _loyaltyAwardService = loyaltyAwardService;
        _auditTrail = auditTrail;
        _notificationSender = notificationSender;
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
        else
        {
            await EnsureSessionMatchesAsync(request, orderRef, cancellationToken);
        }

        await EnsureNotPaidAsync(request, orderRef, cancellationToken);

        var now = DateTime.UtcNow;
        // A Guid suffix cannot collide the way a second-resolution timestamp plus 4 random digits can.
        var txnRef = "CASH_" + Guid.NewGuid().ToString("N");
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
            userId: bookingOwner,
            lotId: request.LotId);

        payment.MarkAsCompleted(
            vnpayTransactionNo: txnRef,
            bankCode: "CASH",
            bankTranNo: null,
            cardType: "CASH_COUNTER",
            responseCode: "00",
            payDate: now);

        await _paymentRepository.AddAsync(payment, cancellationToken);
        _auditTrail?.Record(new AuditEntry(AuditModules.Payment, AuditActions.PaymentCashRecord, "PaymentTransaction", payment.Id.ToString())
        {
            LotId = payment.LotId,
            Reason = request.Note,
            After = new { amountVnd = payment.Amount, paymentId = payment.Id }
        });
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
                var outcome = await _bookingGateway.ConfirmWithOutcomeSafeAsync(
                    bookingId, payment.Id, (long)request.Amount, request.PaymentType.ToString(), cancellationToken);
                confirmed = outcome.Status == BookingConfirmationStatus.Confirmed;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Confirming booking {BookingId} after cash payment failed.", bookingId);
                confirmed = false;
            }

            if (!confirmed && await IsBookingConfirmedAsync(bookingId, cancellationToken))
            {
                // The confirm call timed out or failed after Booking applied it: voiding the row now would
                // leave a confirmed booking whose cash is not in the ledger.
                _logger.LogWarning("Booking {BookingId} is Confirmed although the confirm call failed; keeping cash payment {PaymentId}.", bookingId, payment.Id);
                confirmed = true;
            }

            if (!confirmed)
            {
                payment.MarkAsFailed("Không thể xác nhận lượt đặt chỗ với dịch vụ Booking sau khi ghi nhận tiền mặt.");
                _paymentRepository.Update(payment);
                await _unitOfWork.SaveChangesAsync(cancellationToken);

                throw new BadRequestException(PaymentMessages.BookingConfirmFailed, ErrorCodes.CODE_BOOKING_CONFIRM_FAILED);
            }
        }

        if (_loyaltyAwardService != null && payment.UserId.HasValue)
        {
            await _loyaltyAwardService.AwardForPaymentAsync(payment, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation(
            "Cash payment {PaymentId} of {Amount} VND recorded for {PaymentType} {OrderReferenceId} at lot {LotId} by {StaffId}.",
            payment.Id, request.Amount, request.PaymentType, orderRef, request.LotId, request.StaffUserId);

        await ReceiptIssuanceHelper.TryIssueReceiptAsync(
            _sender,
            _logger,
            new CreateReceiptCommand(
                PaymentId: payment.Id,
                PayerName: "Khách thanh toán tiền mặt",
                Notes: request.Note,
                ActorId: request.StaffUserId),
            cancellationToken);

        try
        {
            await _parkingLotGateway.NotifyLotRevenueChangedAsync(request.LotId, "cash_payment", cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Best-effort lot revenue notification failed for cash payment {PaymentId}.", payment.Id);
        }

        await _notificationSender.SendSafeAsync(
            PaymentNotifications.ForCompletedTransaction(payment),
            _logger,
            cancellationToken);

        return new RecordCashPaymentResponseDto(
            payment.Id, payment.TransactionReference, orderRef, payment.PaymentType,
            payment.Amount, "Completed", now, request.StaffUserId);
    }

    private async Task<bool> IsBookingConfirmedAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        try
        {
            var booking = await _bookingGateway.GetBookingDetailsAsync(bookingId, cancellationToken);
            return booking != null && booking.Status.Equals("Confirmed", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Re-reading booking {BookingId} after a failed confirm failed.", bookingId);
            return false;
        }
    }

    /// <summary>Checks the session, final fee, and payment status before accepting cash.</summary>
    /// <param name="request">The operator's cash payment request.</param>
    /// <param name="orderRef">The session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task EnsureSessionMatchesAsync(RecordCashPaymentCommand request, string orderRef, CancellationToken cancellationToken)
    {
        var session = Guid.TryParse(orderRef, out var sessionId)
            ? await _sessionGateway.GetSessionFeeInfoAsync(sessionId, cancellationToken)
            : null;
        if (session == null)
        {
            throw new NotFoundException(PaymentMessages.SessionNotFound, ErrorCodes.CODE_SESSION_NOT_FOUND);
        }

        if (session.ParkingLotId != request.LotId)
        {
            throw new BadRequestException(PaymentMessages.SessionLotMismatch, ErrorCodes.CODE_CASH_LOT_MISMATCH);
        }

        if (session.CheckoutPaymentPending)
        {
            throw new ConflictException("Đang kiểm tra thanh toán. Vui lòng chờ trước khi thu tiền.", ErrorCodes.CODE_CONFLICT);
        }

        if (request.Amount != session.Fee)
        {
            throw new BadRequestException(PaymentMessages.SessionAmountMismatch, ErrorCodes.CODE_PAYMENT_AMOUNT_INVALID);
        }
    }

    private Task EnsureCanRecordAtLotAsync(RecordCashPaymentCommand request, CancellationToken cancellationToken) =>
        LotAccess.EnsureCanActAtLotAsync(
            _parkingLotGateway, request.LotId, request.StaffUserId, request.IsAdmin, request.IsManager, request.IsStaff, cancellationToken);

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
