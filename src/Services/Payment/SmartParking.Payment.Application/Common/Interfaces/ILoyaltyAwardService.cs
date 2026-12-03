using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Service responsible for awarding loyalty points idempotently when parking payments complete.
/// </summary>
public interface ILoyaltyAwardService
{
    /// <summary>
    /// Awards loyalty points to the payer's wallet for an eligible completed payment transaction.
    /// Does not call SaveChanges; participates in the caller's unit of work.
    /// </summary>
    /// <param name="payment">The completed payment transaction.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of points awarded (0 if ineligible, below minimum spend, or already awarded).</returns>
    Task<int> AwardForPaymentAsync(PaymentTransaction payment, CancellationToken cancellationToken = default);
}
