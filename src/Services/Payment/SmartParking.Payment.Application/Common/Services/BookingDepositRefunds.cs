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
    /// <summary>Booking statuses in which a reservation still owns one deposit.</summary>
    public static bool HoldsDeposit(string? bookingStatus) =>
        bookingStatus is not null &&
        (bookingStatus.Equals("Confirmed", StringComparison.OrdinalIgnoreCase)
         || bookingStatus.Equals("Completed", StringComparison.OrdinalIgnoreCase));

    /// <summary>Booking statuses in which the reservation will never be honoured.</summary>
    public static bool IsClosedWithoutService(string? bookingStatus) =>
        bookingStatus is not null &&
        (bookingStatus.Equals("Cancelled", StringComparison.OrdinalIgnoreCase)
         || bookingStatus.Equals("Expired", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Credits <paramref name="percent"/> of a completed payment back to its payer's wallet.
    /// </summary>
    /// <returns>The amount credited, 0 when nothing was due or it was already refunded.</returns>
    public static async Task<decimal> RefundAsync(
        IWalletRepository wallets,
        PaymentTransaction payment,
        int percent,
        string reason,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (payment.Status != PaymentStatus.Completed || payment.UserId is not Guid userId)
        {
            return 0m;
        }

        var amount = Math.Round(payment.Amount * Math.Clamp(percent, 0, 100) / 100m, 0, MidpointRounding.AwayFromZero);
        if (amount <= 0)
        {
            return 0m;
        }

        var wallet = await wallets.GetByUserIdAsync(userId, cancellationToken);
        if (wallet == null)
        {
            logger.LogWarning("No wallet for user {UserId}; refund of payment {Reference} needs manual handling", userId, payment.TransactionReference);
            return 0m;
        }

        if (await wallets.HasRefundForReferenceAsync(wallet.Id, payment.TransactionReference, cancellationToken))
        {
            return 0m;
        }

        var balanceBefore = wallet.Balance;
        var description = $"Hoàn tiền đặt chỗ: {reason}";
        wallet.Refund(amount, description);
        await wallets.UpdateAsync(wallet, cancellationToken);
        await wallets.AddTransactionAsync(
            WalletTransaction.CreateRefund(wallet.Id, userId, amount, balanceBefore, description, payment.TransactionReference),
            cancellationToken);

        logger.LogInformation("Refunded {Amount} VND of payment {Reference} to wallet {WalletId}: {Reason}",
            amount, payment.TransactionReference, wallet.Id, reason);
        return amount;
    }
}
