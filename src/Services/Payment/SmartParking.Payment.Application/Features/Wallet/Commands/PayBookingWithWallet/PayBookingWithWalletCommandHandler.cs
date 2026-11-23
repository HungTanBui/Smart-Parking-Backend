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
    private readonly IPinHasher? _pinHasher;
    private readonly ISender? _sender;
    private readonly ILoyaltyAwardService? _loyaltyAwardService;
    private readonly IParkingLotGateway? _parkingLotGateway;
    private readonly ILogger<PayBookingWithWalletCommandHandler> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="PayBookingWithWalletCommandHandler"/>.
    /// </summary>
    public PayBookingWithWalletCommandHandler(
        IWalletRepository walletRepository,
        IPaymentRepository paymentRepository,
        IBookingServiceGateway bookingServiceGateway,
        IUnitOfWork unitOfWork,
        ILogger<PayBookingWithWalletCommandHandler> logger,
        IPinHasher? pinHasher = null,
        ISender? sender = null,
        ILoyaltyAwardService? loyaltyAwardService = null,
        IParkingLotGateway? parkingLotGateway = null)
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
    }

    /// <summary>
    /// Pays a pending reservation or monthly subscription order from the user's SPACEIN wallet,
    /// enforcing daily limits, PIN checks, double-payment guards, and compensating refunds on confirmation failure.
    /// </summary>
    /// <param name="request">The wallet payment command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Wallet transaction and payment confirmation details.</returns>
    public async Task<PayBookingWithWalletResponseDto> Handle(PayBookingWithWalletCommand request, CancellationToken cancellationToken)
    {
        // 1. Kiểm tra ví người dùng
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            throw new NotFoundException(PaymentMessages.WalletNotFound);
        }

        if (wallet.Status != WalletStatus.Active)
        {
            throw new BadRequestException(PaymentMessages.WalletLocked, ErrorCodes.CODE_WALLET_LOCKED);
        }

        // 2. Tra cứu thông tin lượt đặt chỗ từ Parking Service
        var booking = await _bookingServiceGateway.GetBookingDetailsAsync(request.BookingId, cancellationToken);
        if (booking == null)
        {
            throw new NotFoundException(PaymentMessages.BookingNotFound);
        }

        if (booking.UserId != Guid.Empty && booking.UserId != request.UserId)
        {
            throw new ForbiddenException("Bạn không có quyền thanh toán cho lượt đặt chỗ này.", ErrorCodes.CODE_FORBIDDEN);
        }

        if (!booking.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException(
                $"Lượt đặt chỗ không ở trạng thái chờ thanh toán (hiện tại: {booking.Status}).",
                ErrorCodes.CODE_BOOKING_ALREADY_CONFIRMED);
        }

        var now = DateTime.UtcNow;
        if (booking.IsHoldExpired || booking.HoldExpiresAt <= now)
        {
            throw new BadRequestException(PaymentMessages.BookingExpired, ErrorCodes.CODE_BOOKING_EXPIRED);
        }

        // A gateway payment may already have completed while Booking still shows Pending (F3).
        var alreadyPaidBooking = await _paymentRepository.GetCompletedByOrderReferenceIdAsync(
            request.BookingId.ToString(), PaymentType.BookingDeposit, cancellationToken);
        var alreadyPaidSubscription = await _paymentRepository.GetCompletedByOrderReferenceIdAsync(
            request.BookingId.ToString(), PaymentType.MonthlySubscription, cancellationToken);
        if ((alreadyPaidBooking is { Count: > 0 }) || (alreadyPaidSubscription is { Count: > 0 }))
        {
            throw new ConflictException(PaymentMessages.BookingAlreadyPaid, ErrorCodes.CODE_BOOKING_ALREADY_PAID);
        }

        // 3. Kiểm tra hạn mức chi tiêu trong ngày
        var totalAmount = booking.TotalAmount;
        var todaySpent = await _walletRepository.GetDailySpentAmountAsync(wallet.Id, DateTime.UtcNow.Date, cancellationToken);
        if (wallet.DailySpendingLimit > 0 && todaySpent + totalAmount > wallet.DailySpendingLimit)
        {
            throw new BadRequestException(
                string.Format(PaymentMessages.DailySpendingLimitExceeded, wallet.DailySpendingLimit, todaySpent),
                ErrorCodes.CODE_DAILY_SPENDING_LIMIT_EXCEEDED);
        }

        // 4. Kiểm tra hạn mức thanh toán không cần PIN
        if (wallet.PinFreePaymentLimit > 0 && totalAmount > wallet.PinFreePaymentLimit)
        {
            if (string.IsNullOrWhiteSpace(request.Pin))
            {
                throw new BadRequestException(
                    string.Format(PaymentMessages.PinRequiredForAmount, totalAmount, wallet.PinFreePaymentLimit),
                    ErrorCodes.CODE_PIN_REQUIRED);
            }

            if (!wallet.HasPin)
            {
                throw new BadRequestException(PaymentMessages.WalletPinNotSet, ErrorCodes.CODE_WALLET_PIN_NOT_SET);
            }

            if (_pinHasher != null)
            {
                var isPinValid = _pinHasher.VerifyPin(request.Pin, wallet.PinHash!);
                if (!isPinValid)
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
            }
        }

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
        var baseDesc = $"Thanh toán đỗ xe{slotInfo}{codeInfo}";

        var description = string.IsNullOrWhiteSpace(request.Note) || request.Note.Trim().StartsWith("Thanh toán")
            ? baseDesc
            : $"{baseDesc} - {request.Note.Trim()}";

        wallet.Deduct(totalAmount);
        await _walletRepository.UpdateAsync(wallet, cancellationToken);

        // 7. Ghi nhận giao dịch ví (WalletTransaction)
        var txnRef = "PAY_RES_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "_" + Random.Shared.Next(1000, 9999);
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
            paymentType: PaymentType.BookingDeposit,
            orderReferenceId: request.BookingId.ToString(),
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

        // 10. Gọi Booking Service để xác nhận đặt chỗ (ConfirmReservation); nếu thất bại thì hoàn tiền bù trừ (Compensating Transaction)
        bool confirmed;
        try
        {
            confirmed = await _bookingServiceGateway.ConfirmBookingAsync(request.BookingId, paymentTx.Id, (long)totalAmount, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gọi Booking service xác nhận đặt chỗ {BookingId}. Tiến hành hoàn tiền ví.", request.BookingId);
            confirmed = false;
        }

        if (!confirmed)
        {
            _logger.LogWarning("Xác nhận đặt chỗ {BookingId} thất bại. Thực hiện hoàn tiền bù trừ {Amount} VND cho ví {WalletId}.",
                request.BookingId, totalAmount, wallet.Id);

            var balanceBeforeRefund = wallet.Balance;
            var refundDesc = $"Hoàn tiền tự động do xác nhận đặt chỗ thất bại{codeInfo}";
            wallet.Refund(totalAmount);
            await _walletRepository.UpdateAsync(wallet, cancellationToken);

            var refundTx = WalletTransaction.CreateRefund(
                walletId: wallet.Id,
                userId: request.UserId,
                amount: totalAmount,
                balanceBefore: balanceBeforeRefund,
                description: refundDesc,
                referenceId: paymentTx.TransactionReference);
            await _walletRepository.AddTransactionAsync(refundTx, cancellationToken);

            paymentTx.MarkAsFailed("Không thể xác nhận lượt đặt chỗ với dịch vụ Booking. Đã hoàn tiền về ví.");
            _paymentRepository.Update(paymentTx);

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            throw new BadRequestException(
                "Không thể xác nhận lượt đặt chỗ vào lúc này. Số tiền đã được hoàn trả về ví của bạn.",
                ErrorCodes.CODE_BOOKING_ALREADY_CONFIRMED);
        }

        if (_loyaltyAwardService != null)
        {
            await _loyaltyAwardService.AwardForPaymentAsync(paymentTx, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var isLowBalance = wallet.IsLowBalance;
        var lowBalanceAlert = isLowBalance
            ? string.Format(PaymentMessages.LowBalanceAlertFormat, wallet.Balance, wallet.LowBalanceAlertThreshold)
            : null;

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

        return new PayBookingWithWalletResponseDto(
            PaymentId: paymentTx.Id,
            BookingId: request.BookingId,
            BookingCode: booking.Code,
            AmountPaid: totalAmount,
            RemainingBalance: wallet.Balance,
            Status: "Completed",
            PaidAt: now,
            IsLowBalance: isLowBalance,
            LowBalanceAlert: lowBalanceAlert);
    }
}
