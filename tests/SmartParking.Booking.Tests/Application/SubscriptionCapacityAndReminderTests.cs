using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.Features.Subscriptions;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ExpirePendingSubscriptions;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.NotifyExpiringSubscriptions;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.RenewSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionQuote;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Tests.Application;

public class SubscriptionCapacityAndReminderTests
{
    private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private static readonly Guid UserA = Guid.NewGuid();
    private static readonly Guid UserB = Guid.NewGuid();
    private static readonly Guid LotA = Guid.NewGuid();
    private static readonly Guid LotB = Guid.NewGuid();

    private static List<BookableSlotInfo> MakeSlots(Guid lotId, int count, string lotName = "Bãi A") =>
        Enumerable.Range(1, count)
            .Select(i => new BookableSlotInfo(
                Guid.NewGuid(),
                $"A-{i:000}",
                Guid.NewGuid(),
                0,
                Guid.NewGuid(),
                "Zone A",
                "car4",
                "Available",
                lotId,
                lotName,
                IsActive: true,
                IsBookable: true,
                Reason: string.Empty))
            .ToList();

    [Theory]
    [InlineData(100, 30, 29)] // 29/100 = 0.29 < 0.30; 30/100 = 0.30 rejected
    [InlineData(10, 30, 2)]   // 2/10 = 0.20 < 0.30; 3/10 = 0.30 rejected
    [InlineData(4, 30, 1)]    // 1/4 = 0.25 < 0.30
    [InlineData(3, 30, 0)]    // 1/3 = 0.333 >= 0.30
    [InlineData(1, 30, 0)]
    [InlineData(0, 30, 0)]
    [InlineData(100, 25, 24)] // configured threshold < 25%
    public void Policy_StrictLessThanPercent_CalculatesExactIntegerCap(int capacity, int percent, int expectedMax)
    {
        SubscriptionCapacityPolicy.CalculateMaxAllowedSubscriptions(capacity, percent).Should().Be(expectedMax);
    }

    [Fact]
    public void Policy_WouldExceedLimit_RejectsAt30PercentBoundary()
    {
        // Capacity 100 -> max 29
        SubscriptionCapacityPolicy.WouldExceedLimit(28, 100, 30).Should().BeFalse();
        SubscriptionCapacityPolicy.WouldExceedLimit(29, 100, 30).Should().BeTrue();
        SubscriptionCapacityPolicy.CalculateRemainingQuota(28, 100, 30).Should().Be(1);
        SubscriptionCapacityPolicy.CalculateRemainingQuota(29, 100, 30).Should().Be(0);
    }

    [Fact]
    public async Task CreateSubscription_JustBelowAndAt30PercentCap_EnforcesStrictLimit()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero));
        var parking = new Mock<IParkingSlotGateway>();
        parking.Setup(p => p.GetSlotsOfLotAsync(LotA, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSlots(LotA, 100));
        parking.Setup(p => p.GetLotPricingAsync(LotA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var options = new BookingOptions { RequirePolicyConsent = false, MaxLotCapacityPercent = 30 };
        var handler = new CreateSubscriptionCommandHandler(
            subRepo.Object, null, parking.Object, uow.Object,
            NullLogger<CreateSubscriptionCommandHandler>.Instance, options, null,
            new InMemorySubscriptionQuotaLock(), null, clock);

        // 28/100 existing -> adding 1 makes 29/100 (< 30%) -> allowed
        subRepo.Setup(r => r.CountOverlappingLiveSubscriptionsAsync(
                LotA, It.IsAny<DateTime>(), It.IsAny<DateTime>(), clock.GetUtcNow().UtcDateTime, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(28);

        var ok = await handler.Handle(
            new CreateSubscriptionCommand(UserA, LotA, "Random", null, "51A-11111", "car4", clock.GetUtcNow().UtcDateTime, 1),
            CancellationToken.None);
        ok.Should().NotBeNull();

        // 29/100 existing -> adding 1 makes 30/100 (NOT < 30%) -> 409 Conflict
        subRepo.Setup(r => r.CountOverlappingLiveSubscriptionsAsync(
                LotA, It.IsAny<DateTime>(), It.IsAny<DateTime>(), clock.GetUtcNow().UtcDateTime, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(29);

        var act = () => handler.Handle(
            new CreateSubscriptionCommand(UserB, LotA, "Random", null, "51A-22222", "car4", clock.GetUtcNow().UtcDateTime, 1),
            CancellationToken.None);
        var ex = (await act.Should().ThrowAsync<ConflictException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_RANDOM_QUOTA_EXCEEDED);
    }

    [Fact]
    public async Task CreateSubscription_WhenLotCapacityInvalidOrZero_ThrowsBusinessRuleException()
    {
        var parking = new Mock<IParkingSlotGateway>();
        parking.Setup(p => p.GetSlotsOfLotAsync(LotA, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<BookableSlotInfo>
            {
                new(Guid.NewGuid(), "A1", Guid.NewGuid(), 0, Guid.NewGuid(), "Z", "car4", "Maintenance", LotA, "Lot", true, false, "Maintenance"),
                new(Guid.NewGuid(), "A2", Guid.NewGuid(), 0, Guid.NewGuid(), "Z", "car4", "Unavailable", LotA, "Lot", false, false, "Inactive")
            });

        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        var uow = new Mock<IUnitOfWork>();
        var handler = new CreateSubscriptionCommandHandler(
            subRepo.Object, null, parking.Object, uow.Object,
            NullLogger<CreateSubscriptionCommandHandler>.Instance,
            new BookingOptions { RequirePolicyConsent = false });

        var act = () => handler.Handle(
            new CreateSubscriptionCommand(UserA, LotA, "Random", null, "51A-11111", "car4", DateTime.UtcNow, 1),
            CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_LOT_CAPACITY_INVALID);
    }

    [Fact]
    public async Task CreateSubscription_LapsedPendingHoldByUser_ExpiresInlineBeforeCheckingOrder()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero));
        var parking = new Mock<IParkingSlotGateway>();
        parking.Setup(p => p.GetSlotsOfLotAsync(LotA, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSlots(LotA, 10));
        parking.Setup(p => p.GetLotPricingAsync(LotA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        subRepo.Setup(r => r.HasLapsedPendingOrderByUserAsync(UserA, clock.GetUtcNow().UtcDateTime, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        subRepo.Setup(r => r.CountOverlappingLiveSubscriptionsAsync(
                LotA, It.IsAny<DateTime>(), It.IsAny<DateTime>(), clock.GetUtcNow().UtcDateTime, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.Is<ExpirePendingSubscriptionsCommand>(c => c.UserId == UserA), It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new CreateSubscriptionCommandHandler(
            subRepo.Object, null, parking.Object, uow.Object,
            NullLogger<CreateSubscriptionCommandHandler>.Instance,
            new BookingOptions { RequirePolicyConsent = false },
            null, new InMemorySubscriptionQuotaLock(), sender.Object, clock);

        var dto = await handler.Handle(
            new CreateSubscriptionCommand(UserA, LotA, "Random", null, "51A-33333", "car4", clock.GetUtcNow().UtcDateTime, 1),
            CancellationToken.None);

        dto.Should().NotBeNull();
        sender.Verify(s => s.Send(It.Is<ExpirePendingSubscriptionsCommand>(c => c.UserId == UserA), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateSubscription_ConcurrentRequestsAtLastSlot_OnlyOneSucceedsAndPerLotIsIsolated()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 2, 0, 0, TimeSpan.Zero));
        var parking = new Mock<IParkingSlotGateway>();
        parking.Setup(p => p.GetSlotsOfLotAsync(LotA, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSlots(LotA, 10, "Bãi A")); // max = 2
        parking.Setup(p => p.GetSlotsOfLotAsync(LotB, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSlots(LotB, 10, "Bãi B")); // max = 2
        parking.Setup(p => p.GetLotPricingAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        int lotACount = 1; // 1 remaining on Lot A
        int lotBCount = 0; // 2 remaining on Lot B
        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        subRepo.Setup(r => r.CountOverlappingLiveSubscriptionsAsync(
                LotA, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Volatile.Read(ref lotACount));
        subRepo.Setup(r => r.CountOverlappingLiveSubscriptionsAsync(
                LotB, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Volatile.Read(ref lotBCount));
        subRepo.Setup(r => r.AddAsync(It.IsAny<MonthlySubscription>(), It.IsAny<CancellationToken>()))
            .Callback<MonthlySubscription, CancellationToken>((s, _) =>
            {
                if (s.ParkingLotId == LotA) Interlocked.Increment(ref lotACount);
                if (s.ParkingLotId == LotB) Interlocked.Increment(ref lotBCount);
            })
            .Returns(Task.CompletedTask);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new CreateSubscriptionCommandHandler(
            subRepo.Object, null, parking.Object, uow.Object,
            NullLogger<CreateSubscriptionCommandHandler>.Instance,
            new BookingOptions { RequirePolicyConsent = false, MaxLotCapacityPercent = 30 },
            null, new InMemorySubscriptionQuotaLock(), null, clock);

        var start = clock.GetUtcNow().UtcDateTime;
        var t1 = Task.Run(() => handler.Handle(new CreateSubscriptionCommand(UserA, LotA, "Random", null, "51A-10001", "car4", start, 1), CancellationToken.None));
        var t2 = Task.Run(() => handler.Handle(new CreateSubscriptionCommand(UserB, LotA, "Random", null, "51A-10002", "car4", start, 1), CancellationToken.None));
        var tLotB = Task.Run(() => handler.Handle(new CreateSubscriptionCommand(Guid.NewGuid(), LotB, "Random", null, "51A-20001", "car4", start, 1), CancellationToken.None));

        var results = await Task.WhenAll(
            t1.ContinueWith(t => (Exception?)t.Exception?.GetBaseException()),
            t2.ContinueWith(t => (Exception?)t.Exception?.GetBaseException()),
            tLotB.ContinueWith(t => (Exception?)t.Exception?.GetBaseException()));

        // Exactly one succeeded on Lot A and one failed with ConflictException; Lot B succeeded independently.
        var lotAFailures = results[..2].Where(e => e != null).ToList();
        lotAFailures.Should().ContainSingle();
        lotAFailures[0].Should().BeOfType<ConflictException>();
        Volatile.Read(ref lotACount).Should().Be(2);
        results[2].Should().BeNull();
        Volatile.Read(ref lotBCount).Should().Be(1);
    }

    [Fact]
    public async Task RenewSubscription_SameVehicleActivePassAtFullLot_SucceedsWithoutFalseCapRejection()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));
        var now = clock.GetUtcNow().UtcDateTime;
        var (sub, order) = MonthlySubscription.CreatePending(
            UserA, LotA, "Bãi Trung Tâm", SubscriptionPlanType.Random,
            null, null, null, null, "51A-55555", "car4",
            now.AddDays(-28), 1, PricingTerms.Default.MonthlyFee);
        order.MarkAsPaid(Guid.NewGuid(), now.AddDays(-28));
        sub.Activate(now.AddDays(-28)); // Still Active until now + ~2 days

        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);

        var parking = new Mock<IParkingSlotGateway>();
        parking.Setup(p => p.GetSlotsOfLotAsync(LotA, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSlots(LotA, 10)); // max = 2
        parking.Setup(p => p.GetLotPricingAsync(LotA, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        // Even if other passes reached/exceeded cap, renewing an active pass doesn't occupy an additional slot.
        subRepo.Setup(r => r.CountOverlappingLiveSubscriptionsAsync(
                LotA, It.IsAny<DateTime>(), It.IsAny<DateTime>(), now, sub.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(3);

        var resRepo = new Mock<IReservationRepository>();
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new RenewSubscriptionCommandHandler(
            subRepo.Object, resRepo.Object, parking.Object, uow.Object,
            new BookingOptions { MaxLotCapacityPercent = 30 }, new InMemorySubscriptionQuotaLock(), clock);

        var renewal = await handler.Handle(new RenewSubscriptionCommand(sub.Id, UserA, 1), CancellationToken.None);
        renewal.OrderType.Should().Be("Renewal");
    }

    [Fact]
    public async Task RenewSubscription_ExpiredPassWhenLotAtCap_ThrowsConflict()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2027, 1, 5, 0, 0, 0, TimeSpan.Zero));
        var now = clock.GetUtcNow().UtcDateTime;
        var (sub, order) = MonthlySubscription.CreatePending(
            UserA, LotA, "Bãi Trung Tâm", SubscriptionPlanType.Random,
            null, null, null, null, "51A-66666", "car4",
            now.AddMonths(-2), 1, PricingTerms.Default.MonthlyFee);
        order.MarkAsPaid(Guid.NewGuid(), now.AddMonths(-2));
        sub.Activate(now.AddMonths(-2));
        sub.MarkPeriodExpired(now);

        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);
        subRepo.Setup(r => r.CountOverlappingLiveSubscriptionsAsync(
                LotA, It.IsAny<DateTime>(), It.IsAny<DateTime>(), now, sub.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(2); // Lot cap = 2 for 10 slots -> already full

        var parking = new Mock<IParkingSlotGateway>();
        parking.Setup(p => p.GetSlotsOfLotAsync(LotA, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSlots(LotA, 10));

        var handler = new RenewSubscriptionCommandHandler(
            subRepo.Object, new Mock<IReservationRepository>().Object, parking.Object,
            new Mock<IUnitOfWork>().Object, new BookingOptions { MaxLotCapacityPercent = 30 },
            new InMemorySubscriptionQuotaLock(), clock);

        var act = () => handler.Handle(new RenewSubscriptionCommand(sub.Id, UserA, 1), CancellationToken.None);
        (await act.Should().ThrowAsync<ConflictException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_RANDOM_QUOTA_EXCEEDED);
    }

    [Fact]
    public async Task NotifyExpiringSubscriptions_SendsOncePerPeriod_RespectsTimezoneAndFailureRetryAndRenewal()
    {
        // Current UTC: 2026-12-29 03:00Z (= 10:00 +07:00). Sub EndDate: 2026-12-31 16:59Z (= 23:59 31/12/2026 +07:00)
        var nowUtc = new DateTime(2026, 12, 29, 3, 0, 0, DateTimeKind.Utc);
        var clock = new FakeTimeProvider(new DateTimeOffset(nowUtc, TimeSpan.Zero));
        var startUtc = new DateTime(2026, 11, 30, 16, 59, 0, DateTimeKind.Utc);
        var endUtc = new DateTime(2026, 12, 31, 16, 59, 0, DateTimeKind.Utc);

        var (sub, order) = MonthlySubscription.CreatePending(
            UserA, LotA, "Bãi Landmark 81", SubscriptionPlanType.Random,
            null, null, null, null, "51H-88888", "car4",
            startUtc, 1, 1_500_000);
        order.MarkAsPaid(Guid.NewGuid(), startUtc);
        sub.Activate(startUtc);
        sub.GetType().GetProperty(nameof(MonthlySubscription.EndDate))!.SetValue(sub, endUtc);

        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        subRepo.Setup(r => r.GetExpiringActiveSubscriptionsForReminderAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), 3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => sub.ShouldSendExpiryReminder(clock.GetUtcNow().UtcDateTime, 3) ? new List<MonthlySubscription> { sub } : new List<MonthlySubscription>());
        subRepo.Setup(r => r.HasContinuationSubscriptionAsync(
                sub.Id, sub.PlateNumber, sub.ParkingLotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        NotificationMessage? captured = null;
        var notifications = new Mock<INotificationSender>();
        // 1st run fails transiently -> should not mark as sent so next cycle retries cleanly
        notifications.Setup(n => n.TrySendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var handler = new NotifyExpiringSubscriptionsCommandHandler(
            subRepo.Object, notifications.Object, uow.Object,
            NullLogger<NotifyExpiringSubscriptionsCommandHandler>.Instance,
            new BookingOptions { ExpiringReminderDaysBefore = 3 }, clock);

        (await handler.Handle(new NotifyExpiringSubscriptionsCommand(), CancellationToken.None)).Should().Be(0);
        sub.LastExpiryReminderSentAtUtc.Should().BeNull();

        // 2nd run succeeds
        notifications.Setup(n => n.TrySendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()))
            .Callback<NotificationMessage, CancellationToken>((m, _) => captured = m)
            .ReturnsAsync(true);

        (await handler.Handle(new NotifyExpiringSubscriptionsCommand(), CancellationToken.None)).Should().Be(1);
        captured.Should().NotBeNull();
        captured!.Title.Should().Be("Vé tháng sắp hết hạn");
        captured.Body.Should().Contain("51H-88888");
        captured.Body.Should().Contain("Bãi Landmark 81");
        captured.Body.Should().Contain("23:59 31/12/2026"); // UTC+7
        captured.Body.Should().Contain("Gia hạn");
        captured.LinkUrl.Should().Be($"/subscriptions?subscriptionId={sub.Id}");
        captured.SendEmail.Should().BeTrue();
        captured.SendPush.Should().BeTrue();
        captured.DedupKey.Should().Be($"subscription:{sub.Id}:expiring:3d:20261231165900");

        // 3rd run (restart / re-run) does NOT send duplicate
        (await handler.Handle(new NotifyExpiringSubscriptionsCommand(), CancellationToken.None)).Should().Be(0);
        notifications.Verify(n => n.TrySendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Exactly(2));

        // Renewing for next month resets eligibility until 3 days before the new EndDate
        var renewal = sub.CreateRenewalOrder(1, 1_500_000, nowUtc);
        renewal.MarkAsPaid(Guid.NewGuid(), nowUtc);
        sub.ApplyRenewal(renewal.Months, renewal.NewEndDate, renewal.Amount, nowUtc);
        sub.ShouldSendExpiryReminder(nowUtc, 3).Should().BeFalse();

        var nearNextEnd = sub.EndDate.AddDays(-2);
        sub.ShouldSendExpiryReminder(nearNextEnd, 3).Should().BeTrue();
    }

    [Fact]
    public async Task NotifyExpiringSubscriptions_WhenContinuationPassExistsOrCancelled_SkipsReminder()
    {
        var nowUtc = new DateTime(2026, 12, 29, 0, 0, 0, DateTimeKind.Utc);
        var clock = new FakeTimeProvider(new DateTimeOffset(nowUtc, TimeSpan.Zero));
        var (sub, order) = MonthlySubscription.CreatePending(
            UserA, LotA, "Bãi A", SubscriptionPlanType.Random,
            null, null, null, null, "51A-99999", "car4",
            nowUtc.AddDays(-28), 1, 1_500_000);
        order.MarkAsPaid(Guid.NewGuid(), nowUtc.AddDays(-28));
        sub.Activate(nowUtc.AddDays(-28));

        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        subRepo.Setup(r => r.GetExpiringActiveSubscriptionsForReminderAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), 3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<MonthlySubscription> { sub });
        subRepo.Setup(r => r.HasContinuationSubscriptionAsync(
                sub.Id, sub.PlateNumber, sub.ParkingLotId, It.IsAny<DateTime>(), nowUtc, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var notifications = new Mock<INotificationSender>();
        var handler = new NotifyExpiringSubscriptionsCommandHandler(
            subRepo.Object, notifications.Object, new Mock<IUnitOfWork>().Object,
            NullLogger<NotifyExpiringSubscriptionsCommandHandler>.Instance,
            new BookingOptions { ExpiringReminderDaysBefore = 3 }, clock);

        (await handler.Handle(new NotifyExpiringSubscriptionsCommand(), CancellationToken.None)).Should().Be(0);
        notifications.Verify(n => n.TrySendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);

        sub.Cancel(nowUtc);
        sub.ShouldSendExpiryReminder(nowUtc, 3).Should().BeFalse();
    }
}
