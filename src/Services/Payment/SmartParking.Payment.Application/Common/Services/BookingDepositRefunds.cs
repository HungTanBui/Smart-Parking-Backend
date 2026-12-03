using Microsoft.Extensions.Logging;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Common.Services;

/// <summary>
/// Returns booking deposits to the payer's wallet. Every refund is keyed by the payment's transaction reference,
/// so the several paths that may trigger it (late gateway completion, Booking's refund request, cancellation)
/// credit the wallet once. The caller saves the unit of work.
/// </summary>
public static class BookingDepositRefunds
{
    /// <summary>Booking statuses in which a reservation or paid subscription order still owns one deposit.</summary>
    /// <param name="bookingStatus">Current Booking status name returned by Booking Service.</param>
    /// <returns><c>true</c> if the booking currently holds a deposit; otherwise <c>false</c>.</returns>
    public static bool HoldsDeposit(string? bookingStatus) =>
        bookingStatus is not null &&
        (bookingStatus.Equals("Confirmed", StringComparison.OrdinalIgnoreCase)
         || bookingStatus.Equals("Completed", StringComparison.OrdinalIgnoreCase)
         || bookingStatus.Equals("Paid", StringComparison.OrdinalIgnoreCase));

    /// <summary>Booking statuses in which the reservation will never be honoured.</summary>
    public static bool IsClosedWithoutService(string? bookingStatus) =>
        bookingStatus is not null &&
        (bookingStatus.Equals("Cancelled", StringComparison.OrdinalIgnoreCase)
         || bookingStatus.Equals("Expired", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Credits <paramref name="percent"/> of a completed payment back to its payer's SPACEIN wallet (auto-creating a wallet if needed
    /// for gateway payers without one yet). All completed deposits with a user account (including legacy cash deposits) refund
    /// directly to the user's wallet; a pending counter cash refund is only queued when a cash payment has no <see cref="PaymentTransaction.UserId"/>.
    /// </summary>
    /// <param name="payments">Payment repository for queuing cash refunds.</param>
    /// <param name="wallets">Wallet repository for crediting wallet refunds.</param>
    /// <param name="payment">Completed deposit transaction to refund.</param>
    /// <param name="percent">Percentage (0-100) of the deposit to refund.</param>
    /// <param name="reason">Short human-readable refund reason.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="createdWallets">Optional batch map tracking newly created wallets so follow-up deposits reuse them without duplicate adds or updates.</param>
    /// <returns>
    /// The amount refunded or queued as cash due; 0 when nothing was due or it was already refunded. Non-zero means
    /// the unit of work has changes to save.
    /// </returns>
    public static async Task<decimal> RefundAsync(
        IPaymentRepository payments,
        IWalletRepository wallets,
        PaymentTransaction payment,
        int percent,
        string reason,
        ILogger logger,
        CancellationToken cancellationToken,
        IDictionary<Guid, Wallet>? createdWallets = null)
    {
        if (payment.Status != PaymentStatus.Completed)
        {
            return 0m;
        }

        var amount = Math.Round(payment.Amount * Math.Clamp(percent, 0, 100) / 100m, 0, MidpointRounding.AwayFromZero);
        if (amount <= 0)
        {
            return 0m;
        }

        if (payment.PaymentMethod == PaymentMethod.Cash && payment.UserId is null)
        {
            return await QueueCashRefundAsync(payments, payment, amount, reason, logger, cancellationToken);
        }

        if (payment.UserId is not Guid userId)
        {
            return 0m;
        }

        var isNewWallet = false;
        Wallet? wallet = null;
        if (createdWallets != null && createdWallets.TryGetValue(userId, out var pendingWallet))
        {
            wallet = pendingWallet;
            isNewWallet = true;
        }
        else
        {
            wallet = await wallets.GetByUserIdAsync(userId, cancellationToken);
            if (wallet == null)
            {
                wallet = Wallet.Create(userId, 0m);
                await wallets.AddAsync(wallet, cancellationToken);
                if (createdWallets != null)
                {
                    createdWallets[userId] = wallet;
                }
                isNewWallet = true;
                logger.LogInformation("Auto-created wallet {WalletId} for user {UserId} to receive refund of payment {Reference}",
                    wallet.Id, userId, payment.TransactionReference);
            }
        }

        if (await wallets.HasRefundForReferenceAsync(wallet.Id, payment.TransactionReference, cancellationToken))
        {
            return 0m;
        }

        var balanceBefore = wallet.Balance;
        var description = payment.PaymentType == PaymentType.MonthlySubscription
            || reason.Contains("vé tháng", StringComparison.OrdinalIgnoreCase)
            ? $"Hoàn tiền vé tháng: {reason}"
            : $"Hoàn tiền đặt chỗ: {reason}";
        wallet.Refund(amount);
        if (!isNewWallet)
        {
            await wallets.UpdateAsync(wallet, cancellationToken);
        }
        await wallets.AddTransactionAsync(
            WalletTransaction.CreateRefund(wallet.Id, userId, amount, balanceBefore, description, payment.TransactionReference),
            cancellationToken);

        logger.LogInformation("Refunded {Amount} VND of payment {Reference} to wallet {WalletId}: {Reason}",
            amount, payment.TransactionReference, wallet.Id, reason);
        return amount;
    }

    private static async Task<decimal> QueueCashRefundAsync(
        IPaymentRepository payments,
        PaymentTransaction payment,
        decimal amount,
        string reason,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var reference = PaymentTransaction.CashRefundReferencePrefix + payment.TransactionReference;
        if (await payments.GetByReferenceAsync(reference, cancellationToken) != null)
        {
            return 0m;
        }

        await payments.AddAsync(PaymentTransaction.CreateCashRefund(payment, amount, reason), cancellationToken);
        logger.LogInformation("Queued cash refund {Reference} of {Amount} VND at lot {LotId}: {Reason}", reference, amount, payment.LotId, reason);
        return amount;
    }
}
