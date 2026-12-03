using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;

/// <summary>
/// Xử lý thanh toán trực tiếp từ ví cho lượt đặt trước chỗ đỗ (Booking/Reservation).
/// </summary>
public class PayBookingWithWalletCommandHandler : IRequestHandler<PayBookingWithWalletCommand, PayBookingWithWalletResponseDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IBookingServiceGateway _bookingServiceGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPinHasher _pinHasher;
    private readonly ISender? _sender;
    private readonly ILoyaltyAwardService? _loyaltyAwardService;
    private readonly IParkingLotGateway? _parkingLotGateway;
    private readonly INotificationSender? _notificationSender;
    private readonly ILogger<PayBookingWithWalletCommandHandler> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="PayBookingWithWalletCommandHandler"/>.
    /// </summary>
    /// <param name="walletRepository">Stores wallet balances and PIN attempts.</param>
    /// <param name="paymentRepository">Stores payment records.</param>
    /// <param name="bookingServiceGateway">Reads and confirms the order.</param>
    /// <param name="unitOfWork">Persists wallet and payment changes.</param>
    /// <param name="logger">Logs payment outcomes.</param>
    /// <param name="pinHasher">Verifies the submitted wallet PIN.</param>
    /// <param name="sender">Issues receipts when available.</param>
    /// <param name="loyaltyAwardService">Awards loyalty points for completed payments.</param>
    /// <param name="parkingLotGateway">Notifies the lot of revenue changes.</param>
    public PayBookingWithWalletCommandHandler(
        IWalletRepository walletRepository,
        IPaymentRepository paymentRepository,
        IBookingServiceGateway bookingServiceGateway,
        IUnitOfWork unitOfWork,
        ILogger<PayBookingWithWalletCommandHandler> logger,
        IPinHasher pinHasher,
        ISender? sender = null,
        ILoyaltyAwardService? loyaltyAwardService = null,
        IParkingLotGateway? parkingLotGateway = null,
        INotificationSender? notificationSender = null)
    {
        _walletRepository = walletRepository;
        _paymentRepository = paymentRepository;
        _bookingServiceGateway = bookingServiceGateway;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _pinHasher = pinHasher;
        _sender = sender;
        _loyaltyAwardService = loyaltyAwardService;
        _parkingLotGateway = parkingLotGateway;
        _notificationSender = notificationSender;
    }

    /// <summary>
    /// Processes a wallet payment for a reservation or monthly subscription order, enforcing limits, PIN verification,
    /// double-payment guards, and marking uncertain confirmation outcomes for durable background reconciliation.
    /// </summary>
    /// <param name="request">Wallet payment command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment outcome including Completed or Confirming status.</returns>
    public async Task<PayBookingWithWalletResponseDto> Handle(PayBookingWithWalletCommand request, CancellationToken cancellationToken)
    {
        // 1. Kiểm tra ví người dùng
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            throw new NotFoundException(PaymentMessages.WalletNotFound, ErrorCodes.CODE_WALLET_NOT_FOUND);
        }

        if (wallet.Status != WalletStatus.Active)
        {
            throw new BadRequestException(PaymentMessages.WalletLocked, ErrorCodes.CODE_WALLET_LOCKED);
        }

        // 2. Tra cứu thông tin lượt đặt chỗ từ Booking Service
        var booking = await _bookingServiceGateway.GetBookingDetailsAsync(request.BookingId, cancellationToken);
        if (booking == null)
        {
            throw new NotFoundException(PaymentMessages.BookingNotFound, ErrorCodes.CODE_BOOKING_NOT_FOUND);
        }

        if (booking.UserId != Guid.Empty && booking.UserId != request.UserId)
        {
            throw new ForbiddenException("Bạn không có quyền thanh toán cho lượt đặt chỗ này.", ErrorCodes.CODE_FORBIDDEN);
        }

        var isExtensionOrder = booking.IsExtensionOrder
            || string.Equals(booking.OrderKind, "ReservationExtension", StringComparison.OrdinalIgnoreCase);
        var isSubscriptionOrder = !isExtensionOrder && (
            string.Equals(booking.OrderKind, "SubscriptionOrder", StringComparison.OrdinalIgnoreCase)
            || booking.Code.StartsWith("SUBORD-", StringComparison.OrdinalIgnoreCase));
        var paymentType = isExtensionOrder
            ? PaymentType.BookingExtension
            : (isSubscriptionOrder ? PaymentType.MonthlySubscription : PaymentType.BookingDeposit);
        var bookingRef = request.BookingId.ToString();

        var existingCompleted = await _paymentRepository.GetCompletedByOrderReferenceIdAsync(
            bookingRef, paymentType, cancellationToken);
        if (isSubscriptionOrder && existingCompleted is not { Count: > 0 })
        {
            existingCompleted = await _paymentRepository.GetCompletedByOrderReferenceIdAsync(
                bookingRef, PaymentType.BookingDeposit, cancellationToken);
        }

        var pendingReconcile = existingCompleted?.FirstOrDefault(p =>
            p.NeedsBookingReconciliation &&
            p.PaymentMethod == PaymentMethod.Wallet &&
            p.UserId == request.UserId);
        if (pendingReconcile != null)
        {
            if (BookingDepositRefunds.HoldsDeposit(booking.Status) ||
                booking.Status.Equals("Paid", StringComparison.OrdinalIgnoreCase))
            {
                pendingReconcile.MarkBookingReconciled();
                _paymentRepository.Update(pendingReconcile);
                if (_loyaltyAwardService != null)
                {
                    await _loyaltyAwardService.AwardForPaymentAsync(pendingReconcile, cancellationToken);
                }
                await _unitOfWork.SaveChangesAsync(cancellationToken);

                await ReceiptIssuanceHelper.TryIssueReceiptAsync(
                    _sender,
                    _logger,
                    new CreateReceiptCommand(
                        PaymentId: pendingReconcile.Id,
                        LicensePlate: booking.PlateNumber,
                        Notes: pendingReconcile.OrderInfo,
                        ActorId: request.UserId),
                    cancellationToken);

                await _notificationSender.SendSafeAsync(
                    PaymentNotifications.ForCompletedTransaction(pendingReconcile),
                    _logger,
                    cancellationToken);

                return new PayBookingWithWalletResponseDto(
                    PaymentId: pendingReconcile.Id,
                    BookingCode: booking.Code,
                    AmountPaid: pendingReconcile.Amount,
                    RemainingBalance: wallet.Balance,
                    Status: "Completed",
                    PaidAt: pendingReconcile.PayDate ?? pendingReconcile.CreatedAt);
            }

            if (booking.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase) ||
                (isExtensionOrder && booking.Status.Equals("AwaitingPayment", StringComparison.OrdinalIgnoreCase)))
            {
                return new PayBookingWithWalletResponseDto(
                    PaymentId: pendingReconcile.Id,
                    BookingCode: booking.Code,
                    AmountPaid: pendingReconcile.Amount,
                    RemainingBalance: wallet.Balance,
                    Status: "Confirming",
                    PaidAt: pendingReconcile.PayDate ?? pendingReconcile.CreatedAt);
            }
        }

        var isPayableStatus = isExtensionOrder
            ? booking.Status.Equals("AwaitingPayment", StringComparison.OrdinalIgnoreCase)
              || booking.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase)
            : booking.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase);

        if (!isPayableStatus)
        {
            throw new BadRequestException(
                $"Lượt đặt chỗ không ở trạng thái chờ thanh toán (hiện tại: {booking.Status}).",
                ErrorCodes.CODE_BOOKING_ALREADY_CONFIRMED);
        }

        var now = DateTime.UtcNow;
        if (!isExtensionOrder && (booking.IsHoldExpired || booking.HoldExpiresAt <= now))
        {
            throw new BadRequestException(PaymentMessages.BookingExpired, ErrorCodes.CODE_BOOKING_EXPIRED);
        }

        // A gateway or earlier payment may already have completed while Booking still shows Pending (F3).
        if (isExtensionOrder)
        {
            if (existingCompleted is { Count: > 0 })
            {
                throw new ConflictException(PaymentMessages.BookingAlreadyPaid, ErrorCodes.CODE_BOOKING_ALREADY_PAID);
            }
        }
        else
        {
            var alternatePaymentType = paymentType == PaymentType.BookingDeposit
                ? PaymentType.MonthlySubscription
                : PaymentType.BookingDeposit;
            var existingOtherType = await _paymentRepository.GetCompletedByOrderReferenceIdAsync(
                bookingRef, alternatePaymentType, cancellationToken);
            if ((existingCompleted is { Count: > 0 }) || (existingOtherType is { Count: > 0 }))
            {
                throw new ConflictException(PaymentMessages.BookingAlreadyPaid, ErrorCodes.CODE_BOOKING_ALREADY_PAID);
            }
        }

        // 3. Kiểm tra hạn mức chi tiêu trong ngày
        var totalAmount = isExtensionOrder && booking.ExtensionAmount > 0m
            ? booking.ExtensionAmount
            : booking.TotalAmount;
        if (totalAmount <= 0m)
        {
            throw new BadRequestException(PaymentMessages.PaymentAmountMustBePositive, ErrorCodes.CODE_PAYMENT_AMOUNT_INVALID);
        }
        var todaySpent = await _walletRepository.GetDailySpentAmountAsync(wallet.Id, DateTime.UtcNow.Date, cancellationToken);
        if (wallet.DailySpendingLimit > 0 && todaySpent + totalAmount > wallet.DailySpendingLimit)
        {
            throw new BadRequestException(
                string.Format(PaymentMessages.DailySpendingLimitExceeded, wallet.DailySpendingLimit, todaySpent),
                ErrorCodes.CODE_DAILY_SPENDING_LIMIT_EXCEEDED);
        }

        if (string.IsNullOrWhiteSpace(request.Pin))
        {
            throw new BadRequestException(PaymentMessages.PaymentPinRequired, ErrorCodes.CODE_PIN_REQUIRED);
        }

        if (!wallet.HasPin)
        {
            throw new BadRequestException(PaymentMessages.WalletPinNotSet, ErrorCodes.CODE_WALLET_PIN_NOT_SET);
        }

        if (!_pinHasher.VerifyPin(request.Pin, wallet.PinHash!))
        {
            wallet.RecordFailedPinAttempt();
            await _walletRepository.UpdateAsync(wallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var remainingAttempts = Math.Max(0, 5 - wallet.FailedPinAttempts);
            var errorMsg = wallet.Status == WalletStatus.Locked
                ? PaymentMessages.WalletLocked
                : $"Mã PIN không chính xác. Bạn còn {remainingAttempts} lần thử.";
            throw new BadRequestException(errorMsg, ErrorCodes.CODE_INVALID_WALLET_PIN);
        }

        wallet.ResetFailedPinAttempts();

        // 5. Kiểm tra số dư ví
        if (wallet.Balance < totalAmount)
        {
            throw new BadRequestException(
                $"Số dư ví không đủ ({wallet.Balance:N0} VND) để thanh toán lượt đặt chỗ ({totalAmount:N0} VND). Vui lòng nạp thêm tiền vào ví.",
                ErrorCodes.CODE_INSUFFICIENT_WALLET_BALANCE);
        }

        // 6. Trừ tiền ví
        var balanceBefore = wallet.Balance;
        var slotInfo = !string.IsNullOrWhiteSpace(booking.SlotCode) ? $" - Ô {booking.SlotCode}" : "";
        var codeInfo = !string.IsNullOrWhiteSpace(booking.Code) ? $" ({booking.Code})" : "";
        var baseDesc = isExtensionOrder
            ? $"Thanh toán gia hạn đỗ xe{slotInfo}{codeInfo}"
            : $"Thanh toán đỗ xe{slotInfo}{codeInfo}";

        var description = string.IsNullOrWhiteSpace(request.Note) || request.Note.Trim().StartsWith("Thanh toán")
            ? baseDesc
            : $"{baseDesc} - {request.Note.Trim()}";

        wallet.Deduct(totalAmount);
        await _walletRepository.UpdateAsync(wallet, cancellationToken);

        // 7. Ghi nhận giao dịch ví (WalletTransaction)
        var txnRefPrefix = isExtensionOrder ? "PAY_EXT_" : "PAY_RES_";
        var txnRef = txnRefPrefix + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "_" + Random.Shared.Next(1000, 9999);
        var walletTx = WalletTransaction.CreatePayment(
            walletId: wallet.Id,
            userId: request.UserId,
            amount: totalAmount,
            balanceBefore: balanceBefore,
            description: description,
            referenceId: request.BookingId.ToString());

        await _walletRepository.AddTransactionAsync(walletTx, cancellationToken);

        // 8. Ghi nhận bản ghi thanh toán (PaymentTransaction)
        var paymentTx = PaymentTransaction.Create(
            transactionReference: txnRef,
            amount: totalAmount,
            orderInfo: description,
            paymentMethod: PaymentMethod.Wallet,
            paymentType: paymentType,
            orderReferenceId: bookingRef,
            userId: request.UserId,
            lotId: booking.ParkingLotId != Guid.Empty ? booking.ParkingLotId : null);

        paymentTx.MarkAsCompleted(
            vnpayTransactionNo: txnRef,
            bankCode: "WALLET",
            bankTranNo: txnRef,
            cardType: "INTERNAL_WALLET",
            responseCode: "00",
            payDate: now);

        await _paymentRepository.AddAsync(paymentTx, cancellationToken);

        // 9. Commit lưu giao dịch ví và bản ghi thanh toán cục bộ trước khi gọi sang dịch vụ ngoài
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // 10. Gọi Booking Service để xác nhận đặt chỗ; phân biệt từ chối nghiệp vụ với mất phản hồi/timeout
        BookingConfirmationResult outcome;
        try
        {
            outcome = await _bookingServiceGateway.ConfirmWithOutcomeSafeAsync(
                request.BookingId,
                paymentTx.Id,
                (long)totalAmount,
                paymentType.ToString(),
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi không xác định khi gọi Booking service xác nhận đặt chỗ {BookingId}. Đánh dấu chờ đối soát.", request.BookingId);
            outcome = new BookingConfirmationResult(BookingConfirmationStatus.Uncertain, ex.Message);
        }

        if (outcome.Status == BookingConfirmationStatus.Rejected)
        {
            _logger.LogWarning("Xác nhận đặt chỗ {BookingId} bị từ chối ({Reason}). Thực hiện hoàn tiền bù trừ {Amount} VND cho ví {WalletId}.",
                request.BookingId, outcome.Message, totalAmount, wallet.Id);

            await BookingDepositRefunds.RefundAsync(
                _paymentRepository,
                _walletRepository,
                paymentTx,
                100,
                $"xác nhận đặt chỗ thất bại{codeInfo}",
                _logger,
                cancellationToken);

            paymentTx.MarkAsFailed(outcome.Message ?? "Không thể xác nhận lượt đặt chỗ với dịch vụ Booking. Đã hoàn tiền về ví.");
            _paymentRepository.Update(paymentTx);

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            throw new BadRequestException(
                "Không thể xác nhận lượt đặt chỗ vào lúc này. Số tiền đã được hoàn trả về ví của bạn.",
                ErrorCodes.CODE_BOOKING_ALREADY_CONFIRMED);
        }

        if (outcome.Status == BookingConfirmationStatus.Uncertain)
        {
            _logger.LogWarning(
                "Xác nhận đặt chỗ {BookingId} chưa rõ kết quả ({Reason}). Lưu giao dịch {PaymentId} để đối soát bền vững, không hoàn tiền.",
                request.BookingId, outcome.Message, paymentTx.Id);

            paymentTx.MarkPendingBookingReconciliation(
                outcome.Message ?? "Quá thời gian chờ hoặc mất kết nối với dịch vụ đặt chỗ sau khi trừ tiền ví.");
            _paymentRepository.Update(paymentTx);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return new PayBookingWithWalletResponseDto(
                PaymentId: paymentTx.Id,
                BookingCode: booking.Code,
                AmountPaid: totalAmount,
                RemainingBalance: wallet.Balance,
                Status: "Confirming",
                PaidAt: now);
        }

        if (_loyaltyAwardService != null)
        {
            await _loyaltyAwardService.AwardForPaymentAsync(paymentTx, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation(
            "Người dùng {UserId} thanh toán thành công {Amount} VND cho đặt chỗ {BookingId} ({BookingCode}). Số dư ví còn lại: {RemainingBalance}",
            request.UserId, totalAmount, request.BookingId, booking.Code, wallet.Balance);

        await ReceiptIssuanceHelper.TryIssueReceiptAsync(
            _sender,
            _logger,
            new CreateReceiptCommand(
                PaymentId: paymentTx.Id,
                LicensePlate: booking.PlateNumber,
                Notes: description,
                ActorId: request.UserId),
            cancellationToken);

        if (_parkingLotGateway != null && booking.ParkingLotId != Guid.Empty)
        {
            try
            {
                await _parkingLotGateway.NotifyLotRevenueChangedAsync(booking.ParkingLotId, "wallet_payment", cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Best-effort lot revenue notification failed for wallet payment {PaymentId}.", paymentTx.Id);
            }
        }

        await _notificationSender.SendSafeAsync(
            PaymentNotifications.ForCompletedTransaction(paymentTx),
            _logger,
            cancellationToken);

        return new PayBookingWithWalletResponseDto(
            PaymentId: paymentTx.Id,
            BookingCode: booking.Code,
            AmountPaid: totalAmount,
            RemainingBalance: wallet.Balance,
            Status: "Completed",
            PaidAt: now);
    }
}
