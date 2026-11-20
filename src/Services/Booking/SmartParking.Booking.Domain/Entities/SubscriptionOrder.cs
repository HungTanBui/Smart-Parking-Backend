using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Domain.Entities;

/// <summary>
/// Represents a payable order for either initial monthly subscription registration or renewal.
/// </summary>
public class SubscriptionOrder
{
    /// <summary>Unique identifier of the order (used as BookingId/OrderReferenceId in Payment).</summary>
    public Guid Id { get; private set; }

    /// <summary>Human-readable order code (e.g., SUBORD-20261120-123456).</summary>
    public string OrderCode { get; private set; } = string.Empty;

    /// <summary>Parent monthly subscription identifier.</summary>
    public Guid MonthlySubscriptionId { get; private set; }

    /// <summary>Owner user identifier.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Order type (Registration or Renewal).</summary>
    public SubscriptionOrderType OrderType { get; private set; }

    /// <summary>Number of months covered by this order.</summary>
    public int Months { get; private set; }

    /// <summary>Unit monthly fee applied to this order (VND).</summary>
    public long UnitMonthlyFee { get; private set; }

    /// <summary>Total payable amount for this order (VND).</summary>
    public long Amount { get; private set; }

    /// <summary>Target subscription end date (UTC) once this order is paid.</summary>
    public DateTime NewEndDate { get; private set; }

    /// <summary>Current payment status of the order.</summary>
    public SubscriptionOrderStatus Status { get; private set; } = SubscriptionOrderStatus.Pending;

    /// <summary>Payment hold expiration time (UTC).</summary>
    public DateTime HoldExpiresAt { get; private set; }

    /// <summary>Timestamp when payment was confirmed (UTC).</summary>
    public DateTime? PaidAt { get; private set; }

    /// <summary>Payment service transaction ID that settled this order.</summary>
    public Guid? PaymentTransactionId { get; private set; }

    /// <summary>Creation timestamp (UTC).</summary>
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    /// <summary>Last update timestamp (UTC).</summary>
    public DateTime? UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency token.</summary>
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    /// <summary>Parent monthly subscription navigation property.</summary>
    public MonthlySubscription MonthlySubscription { get; private set; } = null!;

    private SubscriptionOrder() { }

    /// <summary>
    /// Creates a new pending subscription order.
    /// </summary>
    /// <param name="monthlySubscriptionId">Parent subscription ID.</param>
    /// <param name="userId">Customer user ID.</param>
    /// <param name="orderType">Registration or Renewal.</param>
    /// <param name="months">Number of months.</param>
    /// <param name="unitMonthlyFee">Monthly fee per month (VND).</param>
    /// <param name="amount">Total amount (VND).</param>
    /// <param name="newEndDateUtc">Resulting subscription end date (UTC).</param>
    /// <param name="holdExpiresAtUtc">Hold expiration time (UTC).</param>
    /// <returns>The new <see cref="SubscriptionOrder"/>.</returns>
    public static SubscriptionOrder CreatePending(
        Guid monthlySubscriptionId,
        Guid userId,
        SubscriptionOrderType orderType,
        int months,
        long unitMonthlyFee,
        long amount,
        DateTime newEndDateUtc,
        DateTime holdExpiresAtUtc,
        MonthlySubscription? subscription = null)
    {
        var now = DateTime.UtcNow;
        return new SubscriptionOrder
        {
            Id = Guid.NewGuid(),
            OrderCode = $"SUBORD-{now:yyyyMMdd}-{Random.Shared.Next(100000, 999999)}",
            MonthlySubscriptionId = monthlySubscriptionId,
            UserId = userId,
            OrderType = orderType,
            Months = months,
            UnitMonthlyFee = unitMonthlyFee,
            Amount = amount,
            NewEndDate = DateTime.SpecifyKind(newEndDateUtc, DateTimeKind.Utc),
            Status = SubscriptionOrderStatus.Pending,
            HoldExpiresAt = DateTime.SpecifyKind(holdExpiresAtUtc, DateTimeKind.Utc),
            CreatedAt = now,
            MonthlySubscription = subscription!
        };
    }

    /// <summary>
    /// Marks the order as paid.
    /// </summary>
    /// <param name="paymentTransactionId">Payment transaction ID.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    public void MarkAsPaid(Guid? paymentTransactionId, DateTime nowUtc)
    {
        if (Status == SubscriptionOrderStatus.Paid)
        {
            return;
        }

        Status = SubscriptionOrderStatus.Paid;
        PaymentTransactionId = paymentTransactionId;
        PaidAt = nowUtc;
        UpdatedAt = nowUtc;
    }

    /// <summary>
    /// Marks the order as expired because the hold window elapsed.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    public void MarkAsExpired(DateTime nowUtc)
    {
        if (Status != SubscriptionOrderStatus.Pending)
        {
            return;
        }

        Status = SubscriptionOrderStatus.Expired;
        UpdatedAt = nowUtc;
    }

    /// <summary>
    /// Cancels the pending order.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    public void Cancel(DateTime nowUtc)
    {
        if (Status != SubscriptionOrderStatus.Pending)
        {
            return;
        }

        Status = SubscriptionOrderStatus.Cancelled;
        UpdatedAt = nowUtc;
    }

    /// <summary>
    /// Marks the order as failed.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    public void MarkAsFailed(DateTime nowUtc)
    {
        Status = SubscriptionOrderStatus.Failed;
        UpdatedAt = nowUtc;
    }

    /// <summary>
    /// Determines whether the payment hold has expired.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <returns>True if pending and past <see cref="HoldExpiresAt"/>.</returns>
    public bool IsHoldExpired(DateTime nowUtc) => Status == SubscriptionOrderStatus.Pending && HoldExpiresAt <= nowUtc;
}
