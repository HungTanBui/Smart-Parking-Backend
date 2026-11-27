using FluentAssertions;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;

namespace SmartParking.Booking.Tests.Domain;

public class SubscriptionLifecycleEdgeCaseTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Creates a random subscription for lifecycle assertions.</summary>
    /// <returns>A subscription and its initial order.</returns>
    private static (MonthlySubscription Subscription, SubscriptionOrder Order) Create() => MonthlySubscription.CreatePending(
        Guid.NewGuid(), Guid.NewGuid(), "Lot", SubscriptionPlanType.Random, null, null, null, null, " 51a12345 ", " ", Now, 1, 100);

    /// <summary>Checks invalid registration months and missing fixed slots are rejected.</summary>
    /// <param name="months">The requested months.</param>
    /// <param name="fixedPlan">Whether a fixed slot is requested.</param>
    [Theory]
    [InlineData(0, false)]
    [InlineData(13, false)]
    [InlineData(1, true)]
    public void CreatePending_InvalidDurationOrFixedSlot_Throws(int months, bool fixedPlan)
    {
        var act = () => MonthlySubscription.CreatePending(Guid.NewGuid(), Guid.NewGuid(), "Lot", fixedPlan ? SubscriptionPlanType.Fixed : SubscriptionPlanType.Random, null, null, null, null, "51A12345", "car4", Now, months, 100);
        if (fixedPlan) act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("slotId");
        else act.Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("months");
    }

    /// <summary>Checks a pending hold expires once and records its failure reason.</summary>
    [Fact]
    public void MarkHoldExpired_PendingSubscription_RecordsExpiryOnce()
    {
        var (subscription, _) = Create();
        subscription.MarkPeriodExpired(Now); subscription.Status.Should().Be(SubscriptionStatus.Pending);
        subscription.MarkHoldExpired(Now); subscription.MarkHoldExpired(Now.AddDays(1));
        subscription.Status.Should().Be(SubscriptionStatus.Expired); subscription.UpdatedAt.Should().Be(Now);
        subscription.FailureReason.Should().Be("Payment hold expired.");
    }

    /// <summary>Checks registration and renewal month guards leave the aggregate unchanged.</summary>
    /// <param name="months">The invalid duration.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    public void CreateRenewalOrder_InvalidMonths_ThrowsWithoutAddingOrder(int months)
    {
        var (subscription, _) = Create();
        subscription.Activate(Now);
        subscription.Invoking(s => s.CreateRenewalOrder(months, 100, Now)).Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("additionalMonths");
        subscription.Orders.Should().HaveCount(1);
    }

    /// <summary>Checks unactivated, cancelled, and failed subscriptions cannot renew.</summary>
    /// <param name="state">The state to arrange.</param>
    [Theory]
    [InlineData("Pending")]
    [InlineData("Cancelled")]
    [InlineData("Failed")]
    [InlineData("HoldExpired")]
    public void CreateRenewalOrder_IneligibleState_Throws(string state)
    {
        var (subscription, _) = Create();
        if (state == "Cancelled") { subscription.Activate(Now); subscription.Cancel(Now); }
        if (state == "Failed") { subscription.Activate(Now); subscription.MarkAsFailed("failure"); }
        if (state == "HoldExpired") subscription.MarkHoldExpired(Now);
        subscription.Invoking(s => s.CreateRenewalOrder(1, 100, Now)).Should().Throw<InvalidOperationException>();
        subscription.Orders.Should().HaveCount(1);
    }

    /// <summary>Checks expired renewals start at the supplied current time and update totals only when applied.</summary>
    [Fact]
    public void ApplyRenewal_ExpiredSubscription_ExtendsFromNowAndAddsPaidTotals()
    {
        var (subscription, _) = Create();
        subscription.VehicleType.Should().Be("car4");
        subscription.PlateNumber.Should().Be("51A12345");
        subscription.Activate(Now);
        subscription.Activate(Now.AddDays(1));
        subscription.ActivatedAt.Should().Be(Now);
        subscription.MarkHoldExpired(Now);
        subscription.Status.Should().Be(SubscriptionStatus.Active);
        subscription.MarkPeriodExpired(Now.AddMonths(1));
        var at = Now.AddMonths(2);
        var order = subscription.CreateRenewalOrder(2, 150, at);
        order.NewEndDate.Should().Be(at.AddMonths(2));
        order.Amount.Should().Be(300);
        subscription.TotalAmount.Should().Be(100);
        subscription.ApplyRenewal(2, order.NewEndDate, order.Amount, at);
        subscription.TotalMonths.Should().Be(3);
        subscription.TotalAmount.Should().Be(400);
        subscription.EndDate.Should().Be(order.NewEndDate);
        subscription.Status.Should().Be(SubscriptionStatus.Active);
    }

    /// <summary>Checks cancelling clamps refund percentages and records the reason and timestamp.</summary>
    /// <param name="refund">Requested refund percentage.</param>
    /// <param name="expected">Clamped refund percentage.</param>
    [Theory]
    [InlineData(null, null)]
    [InlineData(-5, 0)]
    [InlineData(45, 45)]
    [InlineData(105, 100)]
    public void Cancel_RefundBoundary_RecordsClampedRefund(int? refund, int? expected)
    {
        var (subscription, _) = Create();
        subscription.Cancel(Now, "reason", refund);
        subscription.Status.Should().Be(SubscriptionStatus.Cancelled);
        subscription.CancellationRefundPercent.Should().Be(expected);
        subscription.CancelledAt.Should().Be(Now);
        subscription.FailureReason.Should().Be("reason");
        subscription.MarkPeriodExpired(Now.AddDays(1));
        subscription.Status.Should().Be(SubscriptionStatus.Cancelled);
    }

    /// <summary>Checks the subscription hold expires only while pending and before its deadline.</summary>
    [Fact]
    public void IsHoldExpired_EvaluatesStatusAndHoldDeadline()
    {
        var (subscription, _) = Create();
        subscription.IsHoldExpired(subscription.HoldExpiresAt.AddSeconds(-1)).Should().BeFalse();
        subscription.IsHoldExpired(subscription.HoldExpiresAt).Should().BeTrue();

        subscription.Activate(Now);
        subscription.IsHoldExpired(DateTime.MaxValue).Should().BeFalse();
    }

    /// <summary>Checks hold boundaries and terminal order transitions are idempotent.</summary>
    [Fact]
    public void Order_PaidOrCancelled_DoesNotExpireOrOverwritePayment()
    {
        var (_, order) = Create();
        order.IsHoldExpired(order.HoldExpiresAt.AddTicks(-1)).Should().BeFalse();
        order.IsHoldExpired(order.HoldExpiresAt).Should().BeTrue();
        var payment = Guid.NewGuid();
        order.MarkAsPaid(payment, Now);
        order.MarkAsPaid(Guid.NewGuid(), Now.AddDays(1));
        order.MarkAsExpired(Now);
        order.Cancel(Now);
        order.PaymentTransactionId.Should().Be(payment);
        order.PaidAt.Should().Be(Now);
        order.Status.Should().Be(SubscriptionOrderStatus.Paid);
        order.IsHoldExpired(DateTime.MaxValue).Should().BeFalse();
        var (_, cancelled) = Create();
        cancelled.Cancel(Now);
        cancelled.Cancel(Now.AddDays(1));
        cancelled.MarkAsExpired(Now);
        cancelled.Status.Should().Be(SubscriptionOrderStatus.Cancelled);
        cancelled.UpdatedAt.Should().Be(Now);
        var (_, expired) = Create();
        expired.MarkAsExpired(Now);
        expired.Status.Should().Be(SubscriptionOrderStatus.Expired);
        expired.MarkAsFailed(Now.AddDays(1));
        expired.Status.Should().Be(SubscriptionOrderStatus.Failed);
        expired.UpdatedAt.Should().Be(Now.AddDays(1));
    }
}
