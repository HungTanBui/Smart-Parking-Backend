using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Common.Services;

/// <summary>
/// Detailed settlement summary broken down by refund channel.
/// </summary>
/// <param name="TotalRefunded">Total amount refunded across all channels.</param>
/// <param name="WalletRefunded">Amount credited directly to the payer's SPACEIN wallet.</param>
/// <param name="CashRefundQueued">Amount queued for counter cash payout.</param>
public sealed record ReservationRefundResult(decimal TotalRefunded, decimal WalletRefunded, decimal CashRefundQueued)
{
    /// <summary>
    /// Normalized channel identifier describing where refunded funds were routed.
    /// </summary>
    public string RefundChannel => (WalletRefunded > 0, CashRefundQueued > 0) switch
    {
        (true, true) => "WalletAndCash",
        (true, false) => "Wallet",
        (false, true) => "CashCounter",
        _ => "None"
    };
}

/// <summary>
/// Settles the deposits of one reservation against its current Booking status.
/// </summary>
public interface IReservationRefundService
{
    /// <summary>
    /// Confirmed/Completed: keeps the one deposit the booking owns and refunds the rest.
    /// Cancelled/Expired: refunds <paramref name="percent"/> of every deposit.
    /// Pending: does nothing; the expiry job asks again once Booking decides.
    /// </summary>
    /// <param name="reservationId">Target reservation identifier.</param>
    /// <param name="percent">Percentage (0-100) to refund when closed without service.</param>
    /// <param name="reason">Short human-readable refund reason.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Total amount refunded: credited to wallets plus cash queued for payout at the counter.</returns>
    Task<decimal> SettleAsync(Guid reservationId, int percent, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Settles deposits against Booking status and returns channel breakdown details.
    /// </summary>
    /// <param name="reservationId">Target reservation identifier.</param>
    /// <param name="percent">Percentage (0-100) to refund when closed without service.</param>
    /// <param name="reason">Short human-readable refund reason.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Settlement totals broken down into wallet vs counter cash.</returns>
    Task<ReservationRefundResult> SettleWithDetailsAsync(Guid reservationId, int percent, string reason, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class ReservationRefundService(
    IPaymentRepository payments,
    IWalletRepository wallets,
    IBookingServiceGateway bookings,
    IUnitOfWork unitOfWork,
    ILogger<ReservationRefundService> logger,
    IParkingLotGateway? parkingLotGateway = null,
    IPayosService? payosService = null) : IReservationRefundService
{
    /// <summary>
    /// Settles all refundable deposits for the specified reservation and returns the total refunded amount.
    /// </summary>
    /// <param name="reservationId">Target reservation identifier.</param>
    /// <param name="percent">Refund percentage (0-100) when closed without service.</param>
    /// <param name="reason">Refund reason stored on wallet/cash refund entries.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Total refunded amount in VND.</returns>
    public async Task<decimal> SettleAsync(Guid reservationId, int percent, string reason, CancellationToken cancellationToken = default)
    {
        var result = await SettleWithDetailsAsync(reservationId, percent, reason, cancellationToken);
        return result.TotalRefunded;
    }

    /// <summary>
    /// Settles all refundable deposits for the specified reservation with wallet vs counter cash breakdown.
    /// </summary>
    /// <param name="reservationId">Target reservation identifier.</param>
    /// <param name="percent">Refund percentage (0-100) when closed without service.</param>
    /// <param name="reason">Refund reason stored on wallet/cash refund entries.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Detailed <see cref="ReservationRefundResult"/>.</returns>
    public async Task<ReservationRefundResult> SettleWithDetailsAsync(Guid reservationId, int percent, string reason, CancellationToken cancellationToken = default)
    {
        var orderRef = reservationId.ToString();
        var bookingDeposits = await payments.GetCompletedByOrderReferenceIdAsync(orderRef, PaymentType.BookingDeposit, cancellationToken);
        var subscriptionDeposits = await payments.GetCompletedByOrderReferenceIdAsync(orderRef, PaymentType.MonthlySubscription, cancellationToken);
        var deposits = (bookingDeposits ?? Array.Empty<PaymentTransaction>())
            .Concat(subscriptionDeposits ?? Array.Empty<PaymentTransaction>())
            .DistinctBy(d => d.Id)
            .OrderBy(d => d.PayDate ?? d.CreatedAt)
            .ToList();
        var pendingTransactions = await payments.GetPendingByOrderReferenceIdAsync(orderRef, cancellationToken) ?? Array.Empty<PaymentTransaction>();
        BookingDetails? prefetched = null;
        if (deposits.Count == 0 && pendingTransactions.Count == 0)
        {
            // A fully discounted booking has no deposit but may still have paid extensions to refund.
            prefetched = await bookings.GetBookingDetailsAsync(reservationId, cancellationToken);
            if (prefetched?.ExtensionIds is not { Count: > 0 })
            {
                return new ReservationRefundResult(0m, 0m, 0m);
            }
        }

        var booking = prefetched ?? await bookings.GetBookingDetailsAsync(reservationId, cancellationToken);
        if (booking == null)
        {
            // Unknown state (not found or Booking unreachable): refunding blindly could pay twice, so let the retry decide.
            throw new InvalidOperationException($"Booking {reservationId} is unavailable; deposit settlement postponed.");
        }

        var createdWallets = new Dictionary<Guid, Wallet>();
        var walletRefunded = 0m;
        var cashRefundQueued = 0m;

        if (BookingDepositRefunds.IsClosedWithoutService(booking.Status))
        {
            var refundablePayments = new List<PaymentTransaction>(deposits);
            if (booking.ExtensionIds is { Count: > 0 })
            {
                // Paid extensions store OrderReferenceId = extensionId rather than reservationId, so load them per extension order.
                foreach (var extensionId in booking.ExtensionIds.Distinct())
                {
                    var extensionPayments = await payments.GetCompletedByOrderReferenceIdAsync(
                        extensionId.ToString(),
                        PaymentType.BookingExtension,
                        cancellationToken);
                    if (extensionPayments is { Count: > 0 })
                    {
                        refundablePayments.AddRange(extensionPayments);
                    }
                }
            }

            // A cancel decides one percentage for money paid before it; money paid after the cancel was never
            // for a live booking and goes back in full. Using the stored value stops a later 100% request from
            // overriding a 0% cancel (review blocker 17/11).
            foreach (var deposit in refundablePayments.DistinctBy(p => p.Id).OrderBy(p => p.PayDate ?? p.CreatedAt))
            {
                var paidAt = deposit.PayDate ?? deposit.CreatedAt;
                var share = booking.CancelledAt is { } cancelledAt && paidAt <= cancelledAt
                    ? booking.CancellationRefundPercent ?? percent
                    : 100;
                var refundedAmount = await BookingDepositRefunds.RefundAsync(
                    payments, wallets, deposit, share, reason, logger, cancellationToken, createdWallets);
                if (RefundsToCashCounter(deposit))
                {
                    cashRefundQueued += refundedAmount;
                }
                else
                {
                    walletRefunded += refundedAmount;
                }
            }

            var isExpired = string.Equals(booking.Status, "Expired", StringComparison.OrdinalIgnoreCase);
            var cancelledPending = await CancelPendingTransactionsSafelyAsync(pendingTransactions, reason, isExpired, cancellationToken);
            var cancelledTotal = walletRefunded + cashRefundQueued;
            if (cancelledTotal > 0 || cancelledPending > 0)
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }

            if (cancelledTotal > 0)
            {
                await NotifyRevenueChangedSafelyAsync(booking.ParkingLotId, reservationId, cancellationToken);
            }

            return new ReservationRefundResult(cancelledTotal, walletRefunded, cashRefundQueued);
        }
        else if (BookingDepositRefunds.HoldsDeposit(booking.Status))
        {
            // The booking owns one deposit: the oldest one not already refunded (a late one may have been
            // refunded at completion, and gateway pay dates are not a reliable order).
            var kept = await FirstNotRefundedAsync(deposits, cancellationToken);
            var toRefund = deposits.Where(d => d.Id != kept?.Id);
            foreach (var deposit in toRefund)
            {
                var refundedAmount = await BookingDepositRefunds.RefundAsync(
                    payments, wallets, deposit, 100, reason, logger, cancellationToken, createdWallets);
                if (RefundsToCashCounter(deposit))
                {
                    cashRefundQueued += refundedAmount;
                }
                else
                {
                    walletRefunded += refundedAmount;
                }
            }

            var total = walletRefunded + cashRefundQueued;
            if (total > 0)
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await NotifyRevenueChangedSafelyAsync(booking.ParkingLotId, reservationId, cancellationToken);
            }

            return new ReservationRefundResult(total, walletRefunded, cashRefundQueued);
        }
        else
        {
            logger.LogInformation("Reservation {ReservationId} is {Status}; deposits settled when it expires or is confirmed", reservationId, booking.Status);
            return new ReservationRefundResult(0m, 0m, 0m);
        }
    }

    /// <summary>
    /// Best-effort cancels pending gateway payment links (PayOS) and marks local pending transactions as cancelled or expired.
    /// </summary>
    /// <param name="pendingTransactions">Pending transactions associated with the closed reservation.</param>
    /// <param name="reason">Cancellation reason passed to PayOS and recorded locally.</param>
    /// <param name="isExpired">Whether the booking expired rather than being cancelled.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of pending transactions marked as cancelled or expired.</returns>
    private async Task<int> CancelPendingTransactionsSafelyAsync(
        IReadOnlyList<PaymentTransaction> pendingTransactions,
        string reason,
        bool isExpired,
        CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var pendingTx in pendingTransactions.DistinctBy(tx => tx.Id))
        {
            if (pendingTx.Status != PaymentStatus.Pending)
            {
                continue;
            }

            if (payosService != null
                && pendingTx.PaymentMethod == PaymentMethod.PayOs
                && long.TryParse(pendingTx.TransactionReference, out var orderCode)
                && orderCode > 0)
            {
                try
                {
                    await payosService.CancelPaymentLinkAsync(orderCode, reason, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    logger.LogWarning(ex,
                        "Best-effort PayOS payment link cancellation failed for orderCode {OrderCode} (TransactionId {TransactionId}).",
                        orderCode, pendingTx.Id);
                }
            }

            if (isExpired)
            {
                pendingTx.MarkAsExpired(reason);
            }
            else
            {
                pendingTx.MarkAsCancelled(reason);
            }
            payments.Update(pendingTx);
            count++;
        }

        return count;
    }

    /// <summary>
    /// Best-effort notifies Parking Service that a reservation refund changed lot revenue metrics.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot identifier.</param>
    /// <param name="reservationId">Settled reservation identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous notification attempt.</returns>
    private async Task NotifyRevenueChangedSafelyAsync(Guid parkingLotId, Guid reservationId, CancellationToken cancellationToken)
    {
        if (parkingLotGateway == null || parkingLotId == Guid.Empty)
        {
            return;
        }

        try
        {
            await parkingLotGateway.NotifyLotRevenueChangedAsync(parkingLotId, "refund", cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Best-effort lot revenue notification failed after refunding reservation {ReservationId}.", reservationId);
        }
    }

    /// <summary>
    /// Determines whether a deposit must be queued for counter cash payout instead of refunded to a SPACEIN wallet.
    /// </summary>
    /// <param name="deposit">Completed deposit transaction being settled.</param>
    /// <returns><c>true</c> only for anonymous cash deposits without a user account; otherwise <c>false</c>.</returns>
    private static bool RefundsToCashCounter(PaymentTransaction deposit) =>
        deposit.PaymentMethod == PaymentMethod.Cash && deposit.UserId is null;

    private async Task<PaymentTransaction?> FirstNotRefundedAsync(IReadOnlyList<PaymentTransaction> deposits, CancellationToken cancellationToken)
    {
        foreach (var deposit in deposits)
        {
            // Anonymous cash deposits (without UserId) are refunded at the counter via a queued cash refund row.
            if (RefundsToCashCounter(deposit))
            {
                if (await payments.GetByReferenceAsync(PaymentTransaction.CashRefundReferencePrefix + deposit.TransactionReference, cancellationToken) == null)
                {
                    return deposit;
                }

                continue;
            }

            if (deposit.UserId is not Guid userId)
            {
                return deposit;
            }

            var wallet = await wallets.GetByUserIdAsync(userId, cancellationToken);
            if (wallet == null || !await wallets.HasRefundForReferenceAsync(wallet.Id, deposit.TransactionReference, cancellationToken))
            {
                return deposit;
            }
        }

        return null;
    }
}
