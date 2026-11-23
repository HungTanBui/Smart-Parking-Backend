using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Domain.Entities;

/// <summary>
/// Entity representing a payment transaction record in the Smart Parking System.
/// </summary>
public class PaymentTransaction
{
    /// <summary>
    /// Gets the unique identifier of the payment transaction.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Gets the unique transaction reference generated for external gateway tracking (vnp_TxnRef).
    /// </summary>
    public string TransactionReference { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the associated business entity identifier (Session ID, Booking ID, or Subscription ID).
    /// </summary>
    public string? OrderReferenceId { get; private set; }

    /// <summary>
    /// Gets the identifier of the user who initiated the payment, if authenticated.
    /// </summary>
    public Guid? UserId { get; private set; }

    /// <summary>
    /// Gets the parking lot where a cash payment was taken (set for cash payments and cash refunds only).
    /// </summary>
    public Guid? LotId { get; private set; }

    /// <summary>
    /// Gets the transaction amount in Vietnam Dong (VND).
    /// </summary>
    public decimal Amount { get; private set; }

    /// <summary>
    /// Gets the payment method utilized.
    /// </summary>
    public PaymentMethod PaymentMethod { get; private set; }

    /// <summary>
    /// Gets the category/type of the payment.
    /// </summary>
    public PaymentType PaymentType { get; private set; }

    /// <summary>
    /// Gets the current execution status of the transaction.
    /// </summary>
    public PaymentStatus Status { get; private set; }

    /// <summary>
    /// Gets the description or summary of the order.
    /// </summary>
    public string OrderInfo { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the transaction reference number provided by VNPAY or PayOS.
    /// </summary>
    public string? VnpayTransactionNo { get; private set; }

    /// <summary>
    /// Gets the bank code used by customer on payment gateway (e.g., NCB, VCB).
    /// </summary>
    public string? BankCode { get; private set; }

    /// <summary>
    /// Gets the bank transaction reference number.
    /// </summary>
    public string? BankTranNo { get; private set; }

    /// <summary>
    /// Gets the card or payment instrument type (e.g., ATM, QR, Credit, VietQR).
    /// </summary>
    public string? CardType { get; private set; }

    /// <summary>
    /// Gets the response code returned by the payment gateway.
    /// </summary>
    public string? VnpayResponseCode { get; private set; }

    /// <summary>
    /// Gets the timestamp when payment was confirmed successful by gateway.
    /// </summary>
    public DateTime? PayDate { get; private set; }

    /// <summary>
    /// Gets the error or cancellation reason if payment did not succeed.
    /// </summary>
    public string? FailureReason { get; private set; }

    /// <summary>
    /// Gets the number of processing/reconciliation retry attempts.
    /// </summary>
    public int RetryCount { get; private set; } = 0;

    /// <summary>
    /// Gets the UTC timestamp when this record was last retried.
    /// </summary>
    public DateTime? LastRetryAtUtc { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when this transaction expired.
    /// </summary>
    public DateTime? ExpiredAtUtc { get; private set; }

    /// <summary>
    /// Gets whether a wallet or cash payment completed locally but still awaits deterministic confirmation
    /// or rejection reconciliation with Booking Service.
    /// </summary>
    public bool NeedsBookingReconciliation { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when this record was created.
    /// </summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when this record was last modified.
    /// </summary>
    public DateTime? UpdatedAt { get; private set; }

    /// <summary>
    /// Protected constructor for EF Core.
    /// </summary>
    protected PaymentTransaction() { }

    /// <summary>
    /// Creates a new payment transaction instance with initial Pending status.
    /// </summary>
    /// <param name="transactionReference">Unique gateway reference code.</param>
    /// <param name="amount">Transaction amount in VND.</param>
    /// <param name="orderInfo">Order description.</param>
    /// <param name="paymentMethod">Payment method.</param>
    /// <param name="paymentType">Payment type.</param>
    /// <param name="orderReferenceId">Optional linked entity reference ID.</param>
    /// <param name="userId">Optional user ID.</param>
    /// <param name="lotId">Optional parking lot where cash was taken.</param>
    /// <returns>A new PaymentTransaction instance.</returns>
    public static PaymentTransaction Create(
        string transactionReference,
        decimal amount,
        string orderInfo,
        PaymentMethod paymentMethod = PaymentMethod.Vnpay,
        PaymentType paymentType = PaymentType.SessionFee,
        string? orderReferenceId = null,
        Guid? userId = null,
        Guid? lotId = null)
    {
        if (string.IsNullOrWhiteSpace(transactionReference))
            throw new ArgumentException("Transaction reference cannot be empty.", nameof(transactionReference));

        if (amount <= 0)
            throw new ArgumentException("Payment amount must be greater than zero.", nameof(amount));

        return new PaymentTransaction
        {
            Id = Guid.NewGuid(),
            TransactionReference = transactionReference.Trim(),
            Amount = amount,
            OrderInfo = string.IsNullOrWhiteSpace(orderInfo) ? "Payment for Smart Parking" : orderInfo.Trim(),
            PaymentMethod = paymentMethod,
            PaymentType = paymentType,
            Status = PaymentStatus.Pending,
            OrderReferenceId = orderReferenceId?.Trim(),
            UserId = userId,
            LotId = lotId,
            CreatedAt = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Creates the Pending "cash refund due" ledger entry for a cash payment; its reference is derived from the
    /// original one so the unique reference index allows only one per payment.
    /// </summary>
    /// <param name="original">The cash payment being refunded.</param>
    /// <param name="amount">Amount to hand back in VND.</param>
    /// <param name="reason">Why the refund is due.</param>
    /// <returns>A Pending cash refund entry.</returns>
    public static PaymentTransaction CreateCashRefund(PaymentTransaction original, decimal amount, string reason)
    {
        var info = $"Hoàn tiền mặt tại quầy: {reason}";
        return Create(
            CashRefundReferencePrefix + original.TransactionReference,
            amount,
            info.Length > 255 ? info[..255] : info,
            PaymentMethod.Cash,
            PaymentType.CashRefund,
            original.OrderReferenceId,
            original.UserId,
            original.LotId);
    }

    /// <summary>Prefix of the reference of a cash refund entry.</summary>
    public const string CashRefundReferencePrefix = "CASHREFUND_";

    /// <summary>
    /// Marks a pending cash refund as handed back at the counter.
    /// </summary>
    /// <param name="staffUserId">Staff member who paid the cash out.</param>
    /// <param name="note">Optional note.</param>
    /// <returns>False when it was not a pending cash refund (already paid out or wrong type).</returns>
    public bool MarkCashRefundPaidOut(Guid staffUserId, string? note)
    {
        if (PaymentType != PaymentType.CashRefund || Status != PaymentStatus.Pending)
        {
            return false;
        }

        var info = $"{OrderInfo} | Đã chi bởi {staffUserId}" + (string.IsNullOrWhiteSpace(note) ? "" : $": {note.Trim()}");
        OrderInfo = info.Length > 255 ? info[..255] : info;
        Status = PaymentStatus.Completed;
        PayDate = DateTime.UtcNow;
        UpdatedAt = PayDate;
        return true;
    }

    /// <summary>
    /// Marks the payment transaction as completed/success with gateway transaction details.
    /// </summary>
    public void MarkAsCompleted(
        string? vnpayTransactionNo,
        string? bankCode,
        string? bankTranNo,
        string? cardType,
        string? responseCode,
        DateTime? payDate)
    {
        Status = PaymentStatus.Success;
        VnpayTransactionNo = vnpayTransactionNo;
        BankCode = bankCode;
        BankTranNo = bankTranNo;
        CardType = cardType;
        VnpayResponseCode = responseCode ?? "00";
        PayDate = payDate ?? DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Marks the payment transaction as failed and clears any pending booking reconciliation flag.
    /// </summary>
    /// <param name="reason">Failure description or gateway message.</param>
    /// <param name="responseCode">Gateway error code.</param>
    public void MarkAsFailed(string reason, string? responseCode = null)
    {
        Status = PaymentStatus.Failed;
        NeedsBookingReconciliation = false;
        FailureReason = reason;
        VnpayResponseCode = responseCode;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Marks a completed payment as requiring durable reconciliation with Booking Service after an uncertain outcome.
    /// </summary>
    /// <param name="reason">Diagnostic summary of the uncertain Booking response or timeout.</param>
    public void MarkPendingBookingReconciliation(string reason)
    {
        NeedsBookingReconciliation = true;
        FailureReason = string.IsNullOrWhiteSpace(reason)
            ? null
            : (reason.Length > 500 ? reason[..500] : reason.Trim());
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Records an unsuccessful reconciliation probe attempt while retaining the pending reconciliation flag.
    /// </summary>
    /// <param name="reason">Optional updated failure or status note.</param>
    public void RecordReconciliationAttempt(string? reason = null)
    {
        RetryCount++;
        LastRetryAtUtc = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(reason))
        {
            FailureReason = reason.Length > 500 ? reason[..500] : reason.Trim();
        }
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Marks the transaction as durably reconciled once Booking confirmation is verified.
    /// </summary>
    public void MarkBookingReconciled()
    {
        NeedsBookingReconciliation = false;
        FailureReason = null;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Marks the payment transaction as cancelled.
    /// </summary>
    /// <param name="reason">Cancellation explanation.</param>
    public void MarkAsCancelled(string reason)
    {
        Status = PaymentStatus.Canceled;
        FailureReason = reason;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Marks the payment transaction as canceled due to persistent network failure after max retries.
    /// </summary>
    public void MarkAsCanceledDueToNetwork(int retryCount, string reason)
    {
        Status = PaymentStatus.Canceled;
        RetryCount = retryCount;
        FailureReason = $"Hủy do mất kết nối mạng sau {retryCount} lần thử lại: {reason}";
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Marks the payment transaction as expired after the checkout timeout (e.g. 15 minutes).
    /// </summary>
    public void MarkAsExpired(string reason = "Giao dịch hết hạn thanh toán sau 15 phút")
    {
        Status = PaymentStatus.Expired;
        FailureReason = reason;
        ExpiredAtUtc = DateTime.UtcNow;
        UpdatedAt = DateTime.UtcNow;
    }
}
