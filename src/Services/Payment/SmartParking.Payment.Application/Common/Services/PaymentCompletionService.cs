using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Application.Common.Services;

/// <summary>
/// Completes paid gateway transactions idempotently for VNPAY IPN/return, PayOS webhook and PayOS status polling.
/// </summary>
public class PaymentCompletionService : IPaymentCompletionService
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISender _sender;
    private readonly ILogger<PaymentCompletionService> _logger;
    private readonly IPaymentEventPublisher? _eventPublisher;
    private readonly IBookingServiceGateway? _bookingGateway;
    private readonly ILoyaltyAwardService? _loyaltyAwardService;
    private readonly IParkingLotGateway? _parkingLotGateway;
    private readonly ISessionGateway? _sessionGateway;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentCompletionService"/> class.
    /// </summary>
    public PaymentCompletionService(
        IPaymentRepository paymentRepository,
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork,
        ISender sender,
        ILogger<PaymentCompletionService> logger,
        IPaymentEventPublisher? eventPublisher = null,
        IBookingServiceGateway? bookingGateway = null,
        ILoyaltyAwardService? loyaltyAwardService = null,
        IParkingLotGateway? parkingLotGateway = null,
        ISessionGateway? sessionGateway = null)
    {
        _paymentRepository = paymentRepository;
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
        _sender = sender;
        _logger = logger;
        _eventPublisher = eventPublisher;
        _bookingGateway = bookingGateway;
        _loyaltyAwardService = loyaltyAwardService;
        _parkingLotGateway = parkingLotGateway;
        _sessionGateway = sessionGateway;
    }

    /// <inheritdoc />
    public async Task<bool> CompleteAsync(
        PaymentTransaction transaction,
        PaymentCompletionDetails details,
        CancellationToken cancellationToken = default)
    {
        if (transaction.Status == PaymentStatus.Completed)
        {
            _logger.LogInformation("Payment {PaymentId} is already completed. Skipping.", transaction.Id);
            return false;
        }

        if (transaction.PaymentType == PaymentType.WalletTopup && transaction.UserId.HasValue)
        {
            await CreditWalletAsync(transaction, details, cancellationToken);
        }

        transaction.MarkAsCompleted(
            vnpayTransactionNo: details.GatewayTransactionNo,
            bankCode: details.BankCode,
            bankTranNo: details.BankTranNo,
            cardType: details.CardType,
            responseCode: details.ResponseCode,
            payDate: details.PayDate);

        _paymentRepository.Update(transaction);

        var refunded = transaction.PaymentType is PaymentType.BookingDeposit or PaymentType.MonthlySubscription
            && await RefundIfBookingNotPayableAsync(transaction, cancellationToken);

        if (_loyaltyAwardService != null && !refunded)
        {
            await _loyaltyAwardService.AwardForPaymentAsync(transaction, cancellationToken);
        }

        // A top-up only credits the wallet: Booking confirms reservations from this event, so a top-up
        // carrying a reservation id must never emit it (F1). Publishing before SaveChanges lets the
        // EF outbox store the event in the same transaction as the payment.
        if (_eventPublisher != null && transaction.PaymentType != PaymentType.WalletTopup && !refunded)
        {
            await _eventPublisher.PublishPaymentSucceededAsync(
                new PaymentSucceededEvent(
                    PaymentId: transaction.Id,
                    TransactionReference: transaction.TransactionReference,
                    OrderReferenceId: transaction.OrderReferenceId,
                    UserId: transaction.UserId,
                    Amount: transaction.Amount,
                    PaymentMethod: transaction.PaymentMethod.ToString(),
                    PaymentType: transaction.PaymentType.ToString(),
                    PaidAtUtc: transaction.PayDate ?? DateTime.UtcNow),
                cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Payment {PaymentId} ({Reference}) completed. Amount: {Amount}",
            transaction.Id, transaction.TransactionReference, transaction.Amount);

        await IssueReceiptAsync(transaction, details.PayerName, cancellationToken);
        await TryNotifyLotRevenueChangedAsync(transaction, refunded, cancellationToken);
        return true;
    }

    /// <summary>
    /// Best-effort notifies Parking Service that a non-topup payment completed or triggered an automatic refund.
    /// </summary>
    /// <param name="transaction">Completed payment transaction.</param>
    /// <param name="refunded">Whether the booking deposit was automatically refunded to wallet.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous notification attempt.</returns>
    private async Task TryNotifyLotRevenueChangedAsync(
        PaymentTransaction transaction,
        bool refunded,
        CancellationToken cancellationToken)
    {
        if (_parkingLotGateway == null || transaction.PaymentType == PaymentType.WalletTopup)
        {
            return;
        }

        try
        {
            var lotId = transaction.LotId ?? Guid.Empty;
            if (lotId == Guid.Empty && Guid.TryParse(transaction.OrderReferenceId, out var orderRefId) && orderRefId != Guid.Empty)
            {
                if (transaction.PaymentType is PaymentType.BookingDeposit or PaymentType.MonthlySubscription && _bookingGateway != null)
                {
                    var booking = await _bookingGateway.GetBookingDetailsAsync(orderRefId, cancellationToken);
                    lotId = booking?.ParkingLotId ?? Guid.Empty;
                }
                else if (transaction.PaymentType == PaymentType.SessionFee && _sessionGateway != null)
                {
                    var session = await _sessionGateway.GetSessionFeeInfoAsync(orderRefId, cancellationToken);
                    lotId = session?.ParkingLotId ?? Guid.Empty;
                }
            }

            if (lotId != Guid.Empty)
            {
                var reason = refunded ? "payment_refunded" : "payment_completed";
                await _parkingLotGateway.NotifyLotRevenueChangedAsync(lotId, reason, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Best-effort lot revenue notification failed for payment {PaymentId}.", transaction.Id);
        }
    }

    /// <summary>
    /// The gateway can take the money after the booking was cancelled, expired or paid another way (F4, BUG-02, F3).
    /// The Owner's rule is that such money goes back to the wallet immediately, exactly once.
    /// </summary>
    /// <param name="transaction">Completed payment transaction to inspect.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if an automatic refund was issued; otherwise <c>false</c>.</returns>
    private async Task<bool> RefundIfBookingNotPayableAsync(PaymentTransaction transaction, CancellationToken cancellationToken)
    {
        if (_bookingGateway == null || !Guid.TryParse(transaction.OrderReferenceId, out var bookingId))
        {
            return false;
        }

        var booking = await _bookingGateway.GetBookingDetailsAsync(bookingId, cancellationToken);
        if (booking == null || booking.Status.Equals("Pending", StringComparison.OrdinalIgnoreCase))
        {
            // Pending: Booking confirms from the event. Unknown: Booking rejects the event and requests the refund.
            return false;
        }

        var subject = transaction.PaymentType == PaymentType.MonthlySubscription ? "đơn vé tháng" : "lượt đặt";
        var reason = BookingDepositRefunds.HoldsDeposit(booking.Status)
            ? $"{subject} {booking.Code} đã được thanh toán trước đó"
            : $"{subject} {booking.Code} đã {(booking.Status.Equals("Expired", StringComparison.OrdinalIgnoreCase) ? "hết hạn" : "bị huỷ")} khi tiền về";
        await BookingDepositRefunds.RefundAsync(_paymentRepository, _walletRepository, transaction, 100, reason, _logger, cancellationToken);
        return true;
    }

    private async Task CreditWalletAsync(
        PaymentTransaction transaction,
        PaymentCompletionDetails details,
        CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(transaction.UserId!.Value, cancellationToken);
        if (wallet == null)
        {
            _logger.LogWarning(
                "Wallet not found for user {UserId} while completing top-up {Reference}.",
                transaction.UserId, transaction.TransactionReference);
            return;
        }

        // A second notification (poll vs webhook, IPN vs return) must not credit the same top-up twice.
        var alreadyCredited = await _walletRepository.HasTopupForReferenceAsync(
            wallet.Id, transaction.TransactionReference, cancellationToken);
        if (alreadyCredited)
        {
            _logger.LogInformation(
                "Top-up {Reference} was already credited to wallet {WalletId}. Skipping deposit.",
                transaction.TransactionReference, wallet.Id);
            return;
        }

        var balanceBefore = wallet.Balance;
        wallet.Deposit(transaction.Amount);
        await _walletRepository.UpdateAsync(wallet, cancellationToken);

        var walletTx = WalletTransaction.CreateTopup(
            walletId: wallet.Id,
            userId: transaction.UserId.Value,
            amount: transaction.Amount,
            balanceBefore: balanceBefore,
            description: details.TopupDescription,
            referenceId: transaction.TransactionReference);

        await _walletRepository.AddTransactionAsync(walletTx, cancellationToken);
    }

    private Task IssueReceiptAsync(PaymentTransaction transaction, string payerName, CancellationToken cancellationToken) =>
        ReceiptIssuanceHelper.TryIssueReceiptAsync(
            _sender,
            _logger,
            new CreateReceiptCommand(
                PaymentId: transaction.Id,
                PayerName: payerName,
                ActorId: transaction.UserId,
                ActorEmail: null),
            cancellationToken);
}
