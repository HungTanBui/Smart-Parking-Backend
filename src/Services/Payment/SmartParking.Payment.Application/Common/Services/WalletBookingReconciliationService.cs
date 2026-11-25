using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Common.Services;

/// <summary>
/// Reconciles completed wallet or cash payments whose Booking confirmation outcome was previously uncertain.
/// </summary>
public interface IWalletBookingReconciliationService
{
    /// <summary>
    /// Scans pending reconciliation transactions, retries Booking confirmation idempotently,
    /// and settles a single refund only when Booking is proven to have rejected/closed the order.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of transactions resolved (either confirmed or definitively refunded and failed).</returns>
    Task<int> ReconcilePendingAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Default implementation of <see cref="IWalletBookingReconciliationService"/> using durable DB state and single-key refunds.
/// </summary>
public class WalletBookingReconciliationService : IWalletBookingReconciliationService
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IWalletRepository _walletRepository;
    private readonly IBookingServiceGateway _bookingGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<WalletBookingReconciliationService> _logger;
    private readonly ILoyaltyAwardService? _loyaltyAwardService;
    private readonly ISender? _sender;

    /// <summary>
    /// Initializes a new instance of <see cref="WalletBookingReconciliationService"/>.
    /// </summary>
    /// <param name="paymentRepository">Payment repository.</param>
    /// <param name="walletRepository">Wallet repository.</param>
    /// <param name="bookingGateway">Booking gRPC gateway.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="loyaltyAwardService">Optional loyalty award service.</param>
    /// <param name="sender">Optional MediatR sender for issuing receipts.</param>
    public WalletBookingReconciliationService(
        IPaymentRepository paymentRepository,
        IWalletRepository walletRepository,
        IBookingServiceGateway bookingGateway,
        IUnitOfWork unitOfWork,
        ILogger<WalletBookingReconciliationService> logger,
        ILoyaltyAwardService? loyaltyAwardService = null,
        ISender? sender = null)
    {
        _paymentRepository = paymentRepository;
        _walletRepository = walletRepository;
        _bookingGateway = bookingGateway;
        _unitOfWork = unitOfWork;
        _logger = logger;
        _loyaltyAwardService = loyaltyAwardService;
        _sender = sender;
    }

    /// <summary>
    /// Reconciles all transactions flagged with <c>NeedsBookingReconciliation</c>.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Count of transactions resolved during this sweep.</returns>
    public async Task<int> ReconcilePendingAsync(CancellationToken cancellationToken = default)
    {
        var pending = await _paymentRepository.GetTransactionsNeedingBookingReconciliationAsync(cancellationToken);
        if (pending.Count == 0)
        {
            return 0;
        }

        var resolved = 0;

        foreach (var tx in pending)
        {
            if (!Guid.TryParse(tx.OrderReferenceId, out var bookingId))
            {
                tx.RecordReconciliationAttempt("Mã tham chiếu booking không hợp lệ.");
                _paymentRepository.Update(tx);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                continue;
            }

            var outcome = await _bookingGateway.ConfirmWithOutcomeSafeAsync(
                bookingId,
                tx.Id,
                (long)tx.Amount,
                tx.PaymentType.ToString(),
                cancellationToken);

            if (outcome.Status == BookingConfirmationStatus.Confirmed)
            {
                await MarkReconciledAndFinalizeAsync(tx, bookingId, plateNumber: null, cancellationToken);
                resolved++;
                continue;
            }

            if (outcome.Status == BookingConfirmationStatus.Uncertain)
            {
                tx.RecordReconciliationAttempt(outcome.Message ?? "Booking service vẫn chưa phản hồi.");
                _paymentRepository.Update(tx);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                continue;
            }

            // outcome.Status == Rejected: inspect Booking state to prove this payment was NOT committed before refunding.
            var booking = await _bookingGateway.GetBookingDetailsAsync(bookingId, cancellationToken);
            if (booking == null)
            {
                tx.RecordReconciliationAttempt("Không đọc được trạng thái booking để đối soát.");
                _paymentRepository.Update(tx);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                continue;
            }

            var bookingHoldsFunds = BookingDepositRefunds.HoldsDeposit(booking.Status) ||
                string.Equals(booking.Status, "Paid", StringComparison.OrdinalIgnoreCase);

            var confirmedThisPayment = booking.ConfirmedPaymentTransactionId == tx.Id;
            if (!confirmedThisPayment && bookingHoldsFunds && !booking.ConfirmedPaymentTransactionId.HasValue)
            {
                var completedForOrder = await _paymentRepository.GetCompletedByOrderReferenceIdAsync(
                    bookingId.ToString(),
                    tx.PaymentType,
                    cancellationToken);
                confirmedThisPayment = completedForOrder == null ||
                    completedForOrder.Count <= 1 ||
                    completedForOrder.OrderBy(p => p.PayDate ?? p.CreatedAt).First().Id == tx.Id;
            }

            if (confirmedThisPayment)
            {
                await MarkReconciledAndFinalizeAsync(tx, bookingId, booking.PlateNumber, cancellationToken);
                resolved++;
                continue;
            }

            var canProveRejection = BookingDepositRefunds.IsClosedWithoutService(booking.Status)
                || string.Equals(booking.Status, "Failed", StringComparison.OrdinalIgnoreCase)
                || (string.Equals(booking.Status, "Pending", StringComparison.OrdinalIgnoreCase) && booking.IsHoldExpired)
                || bookingHoldsFunds;

            if (!canProveRejection)
            {
                tx.RecordReconciliationAttempt(outcome.Message ?? $"Chờ xác nhận cuối cùng (trạng thái booking: {booking.Status}).");
                _paymentRepository.Update(tx);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                continue;
            }

            await BookingDepositRefunds.RefundAsync(
                _paymentRepository,
                _walletRepository,
                tx,
                100,
                $"đối soát xác nhận đặt chỗ thất bại ({booking.Code})",
                _logger,
                cancellationToken);

            tx.MarkAsFailed(outcome.Message ?? "Đặt chỗ không thể xác nhận khi đối soát. Đã hoàn tiền về ví.");
            _paymentRepository.Update(tx);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            resolved++;
        }

        return resolved;
    }

    /// <summary>
    /// Clears the pending reconciliation flag, awards loyalty points idempotently, commits, and issues receipt.
    /// </summary>
    /// <param name="tx">Payment transaction confirmed by Booking.</param>
    /// <param name="bookingId">Confirmed booking identifier.</param>
    /// <param name="plateNumber">Optional vehicle plate number if already fetched.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task MarkReconciledAndFinalizeAsync(
        Domain.Entities.PaymentTransaction tx,
        Guid bookingId,
        string? plateNumber,
        CancellationToken cancellationToken)
    {
        tx.MarkBookingReconciled();
        _paymentRepository.Update(tx);

        if (_loyaltyAwardService != null && tx.UserId.HasValue)
        {
            await _loyaltyAwardService.AwardForPaymentAsync(tx, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var plate = plateNumber;
        if (string.IsNullOrWhiteSpace(plate))
        {
            var booking = await _bookingGateway.GetBookingDetailsAsync(bookingId, cancellationToken);
            plate = booking?.PlateNumber;
        }

        await ReceiptIssuanceHelper.TryIssueReceiptAsync(
            _sender,
            _logger,
            new CreateReceiptCommand(
                PaymentId: tx.Id,
                LicensePlate: plate,
                Notes: tx.OrderInfo,
                ActorId: tx.UserId),
            cancellationToken);

        _logger.LogInformation(
            "Reconciled payment {PaymentId} ({TxnRef}) with Booking {BookingId}.",
            tx.Id, tx.TransactionReference, bookingId);
    }
}
