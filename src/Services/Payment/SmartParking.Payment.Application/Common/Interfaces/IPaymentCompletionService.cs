using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Gateway data recorded when a payment is confirmed as paid.
/// </summary>
/// <param name="GatewayTransactionNo">Gateway transaction number.</param>
/// <param name="BankCode">Bank code reported by the gateway.</param>
/// <param name="BankTranNo">Bank transaction number reported by the gateway.</param>
/// <param name="CardType">Card or instrument type.</param>
/// <param name="ResponseCode">Gateway response code.</param>
/// <param name="PayDate">Payment time (UTC).</param>
/// <param name="TopupDescription">Description written on the wallet top-up entry.</param>
/// <param name="PayerName">Payer name printed on the receipt.</param>
public record PaymentCompletionDetails(
    string? GatewayTransactionNo,
    string? BankCode,
    string? BankTranNo,
    string? CardType,
    string? ResponseCode,
    DateTime? PayDate,
    string TopupDescription,
    string PayerName = "Khách hàng");

/// <summary>
/// Single place that turns a paid gateway transaction into Completed, credits the wallet for top-ups and issues the receipt.
/// </summary>
public interface IPaymentCompletionService
{
    /// <summary>
    /// Completes the transaction once. Does nothing when it is already Completed or the top-up was already credited.
    /// Persists changes and issues the receipt.
    /// </summary>
    /// <param name="transaction">The tracked payment transaction.</param>
    /// <param name="details">Gateway data to record.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when this call performed the completion; false when it was already done.</returns>
    Task<bool> CompleteAsync(
        PaymentTransaction transaction,
        PaymentCompletionDetails details,
        CancellationToken cancellationToken = default);
}
