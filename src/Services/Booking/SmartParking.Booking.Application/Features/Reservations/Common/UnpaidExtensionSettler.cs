using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Application.Features.Reservations.Common;

/// <summary>
/// Closes out pay-now extensions the driver never finished paying (wrong PIN, closed the dialog), so they neither block
/// new extensions forever nor stay payable by wallet after the stay ended or was cancelled.
/// </summary>
public static class UnpaidExtensionSettler
{
    /// <summary>Payment type Payment stores for wallet-paid extensions.</summary>
    public const string ExtensionPaymentType = "BookingExtension";

    /// <summary>
    /// Marks each awaiting-payment extension Paid when Payment holds a completed payment for it (the confirm call was
    /// lost), otherwise switches it to pay at exit. Each change is a conditional SQL update committed at once, so it
    /// never overwrites a wallet confirmation that lands in between.
    /// </summary>
    /// <param name="extensions">Extension repository.</param>
    /// <param name="payments">Payment status client; null switches without checking (tests, no Payment).</param>
    /// <param name="reservationId">Reservation whose extensions are settled.</param>
    /// <param name="nowUtc">Fallback paid time when Payment does not return one.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of extensions changed.</returns>
    /// <exception cref="Exception">Propagates when Payment cannot be reached: switching blindly could bill a paid extension twice.</exception>
    public static async Task<int> SettleAsync(
        IReservationExtensionRepository extensions,
        IPaymentStatusClient? payments,
        Guid reservationId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var awaiting = await extensions.GetAwaitingPaymentAsync(reservationId, cancellationToken);
        var settled = 0;
        foreach (var extension in awaiting)
        {
            var evidence = payments == null
                ? null
                : await payments.GetPaymentEvidenceAsync(extension.Id, ExtensionPaymentType, null, cancellationToken);

            var changed = evidence is { IsCompleted: true } && evidence.Amount == extension.AmountVnd &&
                (string.IsNullOrWhiteSpace(evidence.PaymentType) ||
                 string.Equals(evidence.PaymentType, ExtensionPaymentType, StringComparison.OrdinalIgnoreCase))
                ? await extensions.TryMarkPaidAsync(extension.Id, evidence.PaymentId, evidence.PaidAt ?? nowUtc, cancellationToken)
                : await extensions.TrySwitchToPayAtExitAsync(extension.Id, cancellationToken);
            settled += changed ? 1 : 0;
        }

        return settled;
    }

    /// <summary>
    /// Same as <see cref="SettleAsync"/> but never fails the caller: check-out and cancel must go through even when
    /// Payment is down; an unsettled extension is still billed at the gate because it is not Paid.
    /// </summary>
    /// <param name="extensions">Extension repository, null when not wired.</param>
    /// <param name="payments">Payment status client.</param>
    /// <param name="reservationId">Reservation whose extensions are settled.</param>
    /// <param name="nowUtc">Fallback paid time.</param>
    /// <param name="logger">Logger for the skipped case.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when settlement was attempted.</returns>
    public static async Task TrySettleAsync(
        IReservationExtensionRepository? extensions,
        IPaymentStatusClient? payments,
        Guid reservationId,
        DateTime nowUtc,
        ILogger? logger,
        CancellationToken cancellationToken)
    {
        if (extensions == null)
        {
            return;
        }

        try
        {
            await SettleAsync(extensions, payments, reservationId, nowUtc, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger?.LogWarning(ex, "Could not settle awaiting-payment extensions of Reservation={ReservationId}; left as is.", reservationId);
        }
    }
}
