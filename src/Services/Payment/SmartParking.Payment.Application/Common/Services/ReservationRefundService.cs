using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Common.Services;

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
    /// <returns>Total amount credited back to wallets.</returns>
    Task<decimal> SettleAsync(Guid reservationId, int percent, string reason, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class ReservationRefundService(
    IPaymentRepository payments,
    IWalletRepository wallets,
    IBookingServiceGateway bookings,
    IUnitOfWork unitOfWork,
    ILogger<ReservationRefundService> logger) : IReservationRefundService
{
    /// <inheritdoc />
    public async Task<decimal> SettleAsync(Guid reservationId, int percent, string reason, CancellationToken cancellationToken = default)
    {
        var deposits = await payments.GetCompletedByOrderReferenceIdAsync(reservationId.ToString(), PaymentType.BookingDeposit, cancellationToken);
        if (deposits is not { Count: > 0 })
        {
            return 0m;
        }

        var booking = await bookings.GetBookingDetailsAsync(reservationId, cancellationToken);
        if (booking == null)
        {
            // Unknown state (not found or Booking unreachable): refunding blindly could pay twice, so let the retry decide.
            throw new InvalidOperationException($"Booking {reservationId} is unavailable; deposit settlement postponed.");
        }

        IEnumerable<PaymentTransaction> toRefund;
        int refundPercent;
        if (BookingDepositRefunds.IsClosedWithoutService(booking.Status))
        {
            toRefund = deposits;
            refundPercent = percent;
        }
        else if (BookingDepositRefunds.HoldsDeposit(booking.Status))
        {
            // The booking owns one deposit: the oldest one not already refunded (a late one may have been
            // refunded at completion, and gateway pay dates are not a reliable order).
            var kept = await FirstNotRefundedAsync(deposits, cancellationToken);
            toRefund = deposits.Where(d => d.Id != kept?.Id);
            refundPercent = 100;
        }
        else
        {
            logger.LogInformation("Reservation {ReservationId} is {Status}; deposits settled when it expires or is confirmed", reservationId, booking.Status);
            return 0m;
        }

        var total = 0m;
        foreach (var deposit in toRefund)
        {
            total += await BookingDepositRefunds.RefundAsync(wallets, deposit, refundPercent, reason, logger, cancellationToken);
        }

        if (total > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return total;
    }

    private async Task<PaymentTransaction?> FirstNotRefundedAsync(IReadOnlyList<PaymentTransaction> deposits, CancellationToken cancellationToken)
    {
        foreach (var deposit in deposits)
        {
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
