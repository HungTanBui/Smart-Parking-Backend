namespace SmartParking.Booking.Application.Interfaces;

/// <summary>
/// The latest or matching payment status evidence for a reservation or subscription order from Payment Service.
/// </summary>
/// <param name="Status">Payment status name (e.g., Pending, Completed, Failed).</param>
/// <param name="Amount">Amount paid in VND.</param>
/// <param name="PaidAt">When it was paid (UTC).</param>
/// <param name="PaymentId">Optional PaymentTransaction identifier.</param>
/// <param name="PaymentType">Optional payment category (e.g., BookingDeposit, MonthlySubscription).</param>
public sealed record PaymentStatusInfo(
    string Status,
    long Amount,
    DateTime? PaidAt,
    Guid? PaymentId = null,
    string? PaymentType = null)
{
    /// <summary>
    /// Gets whether the payment has completed successfully.
    /// </summary>
    public bool IsCompleted => string.Equals(Status, "Completed", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Summary of a synchronous deposit settlement attempt for a reservation.
/// </summary>
/// <param name="RefundedAmount">Total amount settled across wallet and counter cash.</param>
/// <param name="WalletRefundedAmount">Amount credited directly to the payer's wallet.</param>
/// <param name="CashRefundQueuedAmount">Amount queued for counter cash payout.</param>
/// <param name="RefundChannel">Normalized channel (<c>Wallet</c>, <c>CashCounter</c>, <c>WalletAndCash</c>, or <c>None</c>).</param>
public sealed record DepositSettlementResult(
    long RefundedAmount,
    long WalletRefundedAmount,
    long CashRefundQueuedAmount,
    string RefundChannel);

/// <summary>
/// Client contract for querying payment status and settling deposits with Payment Service.
/// </summary>
public interface IPaymentStatusClient
{
    /// <summary>
    /// Retrieves the latest payment record for a reservation.
    /// </summary>
    /// <param name="reservationId">Reservation identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment status info or null if no payment exists.</returns>
    Task<PaymentStatusInfo?> GetLatestForReservationAsync(Guid reservationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves payment evidence for a reservation or subscription order filtered by expected payment type
    /// and optional specific payment transaction identifier.
    /// </summary>
    /// <param name="orderReferenceId">Reservation or subscription order identifier.</param>
    /// <param name="expectedPaymentType">Expected payment category (BookingDeposit or MonthlySubscription).</param>
    /// <param name="paymentTransactionId">Optional specific payment transaction ID to verify.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching payment evidence info, or <c>null</c> when not found.</returns>
    Task<PaymentStatusInfo?> GetPaymentEvidenceAsync(
        Guid orderReferenceId,
        string expectedPaymentType,
        Guid? paymentTransactionId = null,
        CancellationToken cancellationToken = default) =>
        GetLatestForReservationAsync(orderReferenceId, cancellationToken);

    /// <summary>
    /// Synchronously asks Payment Service to settle deposits held for a reservation when called over gRPC.
    /// Returns <c>null</c> if Payment Service is temporarily unavailable so outbox retries can complete it later.
    /// </summary>
    /// <param name="reservationId">Target reservation identifier.</param>
    /// <param name="refundPercent">Percentage (0-100) to return when closed without service.</param>
    /// <param name="reason">Short reason recorded on wallet/cash refund entries.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Settlement totals and channel, or <c>null</c> on transient failure.</returns>
    Task<DepositSettlementResult?> SettleReservationDepositsAsync(
        Guid reservationId,
        int refundPercent,
        string reason,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates a user-owned loyalty voucher code against the booking subtotal via Payment Service gRPC.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="voucherCode">Redeemed voucher code (e.g., <c>SP20K-XXXXXX</c>).</param>
    /// <param name="orderAmountVnd">Gross booking subtotal in VND.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Tuple of validity flag, approved discount VND, and optional failure message.</returns>
    Task<(bool Valid, long DiscountAmount, string? Message)> ValidateLoyaltyVoucherAsync(
        Guid userId,
        string voucherCode,
        long orderAmountVnd,
        CancellationToken cancellationToken = default) =>
        Task.FromResult((false, 0L, (string?)"Dịch vụ xác thực voucher chưa khả dụng."));
}
