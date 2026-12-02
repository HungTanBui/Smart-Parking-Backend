using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Domain.Entities;

/// <summary>
/// Represents a monthly parking pass subscription (fixed slot or random/flexible slot).
/// </summary>
public class MonthlySubscription
{
    private readonly List<SubscriptionOrder> _orders = new();

    /// <summary>Unique identifier of the monthly subscription.</summary>
    public Guid Id { get; private set; }

    /// <summary>Human-readable subscription code (e.g., SUB-20261120-123456).</summary>
    public string SubscriptionCode { get; private set; } = string.Empty;

    /// <summary>Customer user identifier.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Parking lot identifier.</summary>
    public Guid ParkingLotId { get; private set; }

    /// <summary>Snapshot of the parking lot name at registration.</summary>
    public string? ParkingLotName { get; private set; }

    /// <summary>Slot allocation plan type (Fixed or Random).</summary>
    public SubscriptionPlanType PlanType { get; private set; }

    /// <summary>Floor identifier (populated for Fixed plan; null for Random plan).</summary>
    public Guid? FloorId { get; private set; }

    /// <summary>Zone identifier (populated for Fixed plan; null for Random plan).</summary>
    public Guid? ZoneId { get; private set; }

    /// <summary>Dedicated slot identifier (populated for Fixed plan; null for Random plan).</summary>
    public Guid? SlotId { get; private set; }

    /// <summary>Snapshot of the dedicated slot code (populated for Fixed plan; null for Random plan).</summary>
    public string? SlotCode { get; private set; }

    /// <summary>Registered vehicle license plate number.</summary>
    public string PlateNumber { get; private set; } = string.Empty;

    /// <summary>Vehicle type code (e.g., car4, suv, ev).</summary>
    public string VehicleType { get; private set; } = "car4";

    /// <summary>Subscription validity start time (UTC).</summary>
    public DateTime StartDate { get; private set; }

    /// <summary>Subscription validity end time (UTC).</summary>
    public DateTime EndDate { get; private set; }

    /// <summary>Total number of months purchased across initial registration and renewals.</summary>
    public int TotalMonths { get; private set; }

    /// <summary>Unit monthly fee snapshot at initial registration (VND).</summary>
    public long MonthlyFee { get; private set; }

    /// <summary>Cumulative total amount across registration and paid renewals (VND).</summary>
    public long TotalAmount { get; private set; }

    /// <summary>Current lifecycle status of the subscription.</summary>
    public SubscriptionStatus Status { get; private set; } = SubscriptionStatus.Pending;

    /// <summary>Expiration time of the initial 15-minute payment hold (UTC).</summary>
    public DateTime HoldExpiresAt { get; private set; }

    /// <summary>Timestamp when the subscription was first activated after payment (UTC).</summary>
    public DateTime? ActivatedAt { get; private set; }

    /// <summary>Timestamp when the subscription was cancelled (UTC).</summary>
    public DateTime? CancelledAt { get; private set; }

    /// <summary>
    /// Refund percentage (0-100) decided when the subscription was cancelled; null when not cancelled.
    /// </summary>
    public int? CancellationRefundPercent { get; private set; }

    /// <summary>Reason for cancellation or failure, if any.</summary>
    public string? FailureReason { get; private set; }

    /// <summary>Validity end timestamp (UTC) for which an expiry reminder was last sent.</summary>
    public DateTime? LastExpiryReminderPeriodEndUtc { get; private set; }

    /// <summary>Reminder lead-time threshold (in days) used for the last sent expiry reminder.</summary>
    public int? LastExpiryReminderDays { get; private set; }

    /// <summary>Timestamp (UTC) when the last expiry reminder notification was sent.</summary>
    public DateTime? LastExpiryReminderSentAtUtc { get; private set; }

    /// <summary>Creation timestamp (UTC).</summary>
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;

    /// <summary>Last update timestamp (UTC).</summary>
    public DateTime? UpdatedAt { get; private set; }

    /// <summary>Optimistic concurrency token.</summary>
    public byte[] RowVersion { get; private set; } = Array.Empty<byte>();

    /// <summary>Payment orders (initial registration and renewals) associated with this subscription.</summary>
    public IReadOnlyCollection<SubscriptionOrder> Orders => _orders.AsReadOnly();

    private MonthlySubscription() { }

    /// <summary>
    /// Creates a new monthly subscription in <see cref="SubscriptionStatus.Pending"/> state with an initial registration order.
    /// </summary>
    /// <param name="userId">Customer user ID.</param>
    /// <param name="parkingLotId">Parking lot ID.</param>
    /// <param name="parkingLotName">Snapshot of parking lot name.</param>
    /// <param name="planType">Fixed or Random slot plan.</param>
    /// <param name="floorId">Floor ID (required for Fixed).</param>
    /// <param name="zoneId">Zone ID (required for Fixed).</param>
    /// <param name="slotId">Slot ID (required for Fixed).</param>
    /// <param name="slotCode">Slot code (required for Fixed).</param>
    /// <param name="plateNumber">Vehicle license plate.</param>
    /// <param name="vehicleType">Vehicle type code.</param>
    /// <param name="startDateUtc">Subscription start time (UTC).</param>
    /// <param name="months">Number of months (1..12).</param>
    /// <param name="monthlyFee">Monthly fee per month (VND).</param>
    /// <param name="holdDurationMinutes">Payment hold duration in minutes (default 15).</param>
    /// <returns>Tuple of the created <see cref="MonthlySubscription"/> and its initial <see cref="SubscriptionOrder"/>.</returns>
    public static (MonthlySubscription Subscription, SubscriptionOrder InitialOrder) CreatePending(
        Guid userId,
        Guid parkingLotId,
        string? parkingLotName,
        SubscriptionPlanType planType,
        Guid? floorId,
        Guid? zoneId,
        Guid? slotId,
        string? slotCode,
        string plateNumber,
        string vehicleType,
        DateTime startDateUtc,
        int months,
        long monthlyFee,
        int holdDurationMinutes = 15)
    {
        if (months is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(months), "Months must be between 1 and 12.");
        }

        if (planType == SubscriptionPlanType.Fixed && (!slotId.HasValue || slotId.Value == Guid.Empty))
        {
            throw new ArgumentException("A fixed-slot subscription requires a valid SlotId.", nameof(slotId));
        }

        var now = DateTime.UtcNow;
        var startUtc = DateTime.SpecifyKind(startDateUtc, DateTimeKind.Utc);
        var endUtc = startUtc.AddMonths(months);
        var holdExpiresAt = now.AddMinutes(holdDurationMinutes);
        var totalAmount = monthlyFee * months;

        var subscription = new MonthlySubscription
        {
            Id = Guid.NewGuid(),
            SubscriptionCode = $"SUB-{now:yyyyMMdd}-{Random.Shared.Next(100000, 999999)}",
            UserId = userId,
            ParkingLotId = parkingLotId,
            ParkingLotName = parkingLotName,
            PlanType = planType,
            FloorId = planType == SubscriptionPlanType.Fixed ? floorId : null,
            ZoneId = planType == SubscriptionPlanType.Fixed ? zoneId : null,
            SlotId = planType == SubscriptionPlanType.Fixed ? slotId : null,
            SlotCode = planType == SubscriptionPlanType.Fixed ? slotCode : null,
            PlateNumber = plateNumber.Trim().ToUpperInvariant(),
            VehicleType = string.IsNullOrWhiteSpace(vehicleType) ? "car4" : vehicleType.Trim(),
            StartDate = startUtc,
            EndDate = endUtc,
            TotalMonths = months,
            MonthlyFee = monthlyFee,
            TotalAmount = totalAmount,
            Status = SubscriptionStatus.Pending,
            HoldExpiresAt = holdExpiresAt,
            CreatedAt = now
        };

        var order = SubscriptionOrder.CreatePending(
            subscription.Id,
            userId,
            SubscriptionOrderType.Registration,
            months,
            monthlyFee,
            totalAmount,
            endUtc,
            holdExpiresAt,
            subscription);

        subscription._orders.Add(order);
        return (subscription, order);
    }

    /// <summary>
    /// Creates a pending renewal order for this subscription.
    /// </summary>
    /// <param name="additionalMonths">Number of months to extend (1..12).</param>
    /// <param name="unitMonthlyFee">Current monthly fee per month (VND).</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="holdDurationMinutes">Payment hold duration in minutes (default 15).</param>
    /// <returns>The created pending <see cref="SubscriptionOrder"/>.</returns>
    public SubscriptionOrder CreateRenewalOrder(
        int additionalMonths,
        long unitMonthlyFee,
        DateTime nowUtc,
        int holdDurationMinutes = 15)
    {
        if (additionalMonths is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(additionalMonths), "Months must be between 1 and 12.");
        }

        if (!ActivatedAt.HasValue || Status is SubscriptionStatus.Pending or SubscriptionStatus.Cancelled or SubscriptionStatus.Failed)
        {
            throw new InvalidOperationException("Only an activated subscription (Active or Expired) can be renewed.");
        }

        var baseStart = EndDate > nowUtc ? EndDate : nowUtc;
        var newEndDate = baseStart.AddMonths(additionalMonths);
        var amount = unitMonthlyFee * additionalMonths;
        var holdExpiresAt = nowUtc.AddMinutes(holdDurationMinutes);

        var order = SubscriptionOrder.CreatePending(
            Id,
            UserId,
            SubscriptionOrderType.Renewal,
            additionalMonths,
            unitMonthlyFee,
            amount,
            newEndDate,
            holdExpiresAt,
            this);

        _orders.Add(order);
        UpdatedAt = nowUtc;
        return order;
    }

    /// <summary>
    /// Activates the subscription after its initial registration order is paid.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    public void Activate(DateTime nowUtc)
    {
        if (Status == SubscriptionStatus.Active)
        {
            return;
        }

        Status = SubscriptionStatus.Active;
        ActivatedAt ??= nowUtc;
        UpdatedAt = nowUtc;
    }

    /// <summary>
    /// Applies a paid renewal order to extend the subscription's validity period.
    /// </summary>
    /// <param name="additionalMonths">Number of months added.</param>
    /// <param name="newEndDateUtc">New validity end date (UTC).</param>
    /// <param name="additionalAmount">Amount paid for the renewal (VND).</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    public void ApplyRenewal(int additionalMonths, DateTime newEndDateUtc, long additionalAmount, DateTime nowUtc)
    {
        TotalMonths += additionalMonths;
        EndDate = DateTime.SpecifyKind(newEndDateUtc, DateTimeKind.Utc);
        TotalAmount += additionalAmount;
        Status = SubscriptionStatus.Active;
        UpdatedAt = nowUtc;
    }

    /// <summary>
    /// Marks a pending subscription as expired because its payment hold window elapsed.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    public void MarkHoldExpired(DateTime nowUtc)
    {
        if (Status != SubscriptionStatus.Pending)
        {
            return;
        }

        Status = SubscriptionStatus.Expired;
        FailureReason = "Payment hold expired.";
        UpdatedAt = nowUtc;
    }

    /// <summary>
    /// Marks an active subscription as expired because its validity period ended.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    public void MarkPeriodExpired(DateTime nowUtc)
    {
        if (Status != SubscriptionStatus.Active)
        {
            return;
        }

        Status = SubscriptionStatus.Expired;
        UpdatedAt = nowUtc;
    }

    /// <summary>
    /// Cancels the subscription.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="reason">Optional cancellation reason.</param>
    /// <param name="refundPercent">Optional refund percentage (0-100) decided at cancellation time.</param>
    public void Cancel(DateTime nowUtc, string? reason = null, int? refundPercent = null)
    {
        Status = SubscriptionStatus.Cancelled;
        CancelledAt = nowUtc;
        CancellationRefundPercent = refundPercent is null ? null : Math.Clamp(refundPercent.Value, 0, 100);
        FailureReason = reason;
        UpdatedAt = nowUtc;
    }

    /// <summary>
    /// Marks the subscription as failed (e.g., when the Parking slot hold fails).
    /// </summary>
    /// <param name="reason">Failure reason.</param>
    public void MarkAsFailed(string reason)
    {
        Status = SubscriptionStatus.Failed;
        FailureReason = reason;
        UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// Determines whether the initial 15-minute payment hold has expired.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <returns>True if pending and past <see cref="HoldExpiresAt"/>.</returns>
    public bool IsHoldExpired(DateTime nowUtc) => Status == SubscriptionStatus.Pending && HoldExpiresAt <= nowUtc;

    /// <summary>
    /// Records that an expiry reminder notification was sent for the current subscription period and reminder threshold.
    /// </summary>
    /// <param name="periodEndUtc">The subscription end timestamp (UTC) being reminded.</param>
    /// <param name="daysBefore">The reminder lead-time threshold in days.</param>
    /// <param name="sentAtUtc">The UTC timestamp when the notification was dispatched.</param>
    public void MarkExpiryReminderSent(DateTime periodEndUtc, int daysBefore, DateTime sentAtUtc)
    {
        LastExpiryReminderPeriodEndUtc = DateTime.SpecifyKind(periodEndUtc, DateTimeKind.Utc);
        LastExpiryReminderDays = daysBefore;
        LastExpiryReminderSentAtUtc = DateTime.SpecifyKind(sentAtUtc, DateTimeKind.Utc);
        UpdatedAt = DateTime.SpecifyKind(sentAtUtc, DateTimeKind.Utc);
    }

    /// <summary>
    /// Determines whether this subscription is currently eligible to receive an expiry reminder
    /// for the given <paramref name="daysBefore"/> threshold at <paramref name="nowUtc"/>.
    /// </summary>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="daysBefore">Reminder lead time in days.</param>
    /// <returns>True if active, within the reminder window, not yet reminded for this period/threshold, and not already renewed.</returns>
    public bool ShouldSendExpiryReminder(DateTime nowUtc, int daysBefore)
    {
        if (daysBefore <= 0 || Status != SubscriptionStatus.Active || EndDate <= nowUtc)
        {
            return false;
        }

        var windowEndUtc = nowUtc.AddDays(daysBefore);
        if (EndDate > windowEndUtc)
        {
            return false;
        }

        if (LastExpiryReminderPeriodEndUtc.HasValue &&
            LastExpiryReminderPeriodEndUtc.Value == EndDate &&
            LastExpiryReminderDays == daysBefore)
        {
            return false;
        }

        var hasPaidOrPendingRenewal = _orders.Any(o =>
            o.OrderType == SubscriptionOrderType.Renewal &&
            ((o.Status == SubscriptionOrderStatus.Paid && o.NewEndDate > EndDate) ||
             (o.Status == SubscriptionOrderStatus.Pending && o.HoldExpiresAt > nowUtc)));

        return !hasPaidOrPendingRenewal;
    }
}
