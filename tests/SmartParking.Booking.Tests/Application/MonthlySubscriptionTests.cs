using FluentAssertions;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Constants;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Options;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.Features.Reservations.Queries.GetBookingForGrpc;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CancelSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ConfirmSubscriptionOrder;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ExpirePendingSubscriptions;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.RenewSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionQuote;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;
using SmartParking.Booking.Infrastructure.Consumers;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Booking.Tests.Application;

public class MonthlySubscriptionTests
{
    private readonly Mock<IMonthlySubscriptionRepository> _subRepo = new();
    private readonly Mock<IReservationRepository> _resRepo = new();
    private readonly Mock<IParkingSlotGateway> _parking = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly BookingOptions _options = new() { RequirePolicyConsent = false };

    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid LotId = Guid.NewGuid();
    private static readonly Guid SlotId = Guid.NewGuid();

    public MonthlySubscriptionTests()
    {
        _parking.Setup(p => p.GetLotPricingAsync(LotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);
        _uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
    }

    private static BookableSlotInfo MakeSlot(Guid? id = null, string code = "A-01") =>
        new(id ?? SlotId, code, Guid.NewGuid(), 0, Guid.NewGuid(), "Zone A", "Standard", "Available",
            LotId, "Central Lot", IsActive: true, IsBookable: true, Reason: string.Empty);

    [Fact]
    public async Task CreateFixedSubscription_ShouldThrowFixedPlanDisabled()
    {
        var handler = new CreateSubscriptionCommandHandler(
            _subRepo.Object, _resRepo.Object, _parking.Object, _uow.Object,
            NullLogger<CreateSubscriptionCommandHandler>.Instance, _options);

        var start = DateTime.UtcNow.AddMinutes(5);
        var act = () => handler.Handle(new CreateSubscriptionCommand(
            UserId, LotId, "Fixed", SlotId, "51a-12345", "car4", start, 3), CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.ErrorCode.Should().Be(SmartParking.Booking.Application.Common.Constants.ErrorCodes.CODE_SUBSCRIPTION_FIXED_PLAN_DISABLED);
        _parking.Verify(p => p.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateRandomSubscription_WhenQuotaAvailable_ShouldSucceedWithoutSlotId()
    {
        _parking.Setup(p => p.GetSlotsOfLotAsync(LotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<BookableSlotInfo> { MakeSlot(Guid.NewGuid(), "A-01"), MakeSlot(Guid.NewGuid(), "A-02") });
        _subRepo.Setup(r => r.GetBusyFixedSlotIdsAsync(LotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());
        _subRepo.Setup(r => r.CountOverlappingRandomSubscriptionsAsync(LotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var handler = new CreateSubscriptionCommandHandler(
            _subRepo.Object, _resRepo.Object, _parking.Object, _uow.Object,
            NullLogger<CreateSubscriptionCommandHandler>.Instance, _options);

        var dto = await handler.Handle(new CreateSubscriptionCommand(
            UserId, LotId, "Random", null, "51A-99999", "car4", DateTime.UtcNow, 2), CancellationToken.None);

        dto.PlanType.Should().Be("Random");
        dto.SlotId.Should().BeNull();
        dto.TotalAmount.Should().Be(PricingTerms.Default.MonthlyFee * 2);
        _parking.Verify(p => p.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateRandomSubscription_WhenQuotaExceeded_ShouldThrowConflict()
    {
        _parking.Setup(p => p.GetSlotsOfLotAsync(LotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<BookableSlotInfo> { MakeSlot(Guid.NewGuid(), "A-01") });
        _subRepo.Setup(r => r.GetBusyFixedSlotIdsAsync(LotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());
        _subRepo.Setup(r => r.CountOverlappingRandomSubscriptionsAsync(LotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var handler = new CreateSubscriptionCommandHandler(
            _subRepo.Object, _resRepo.Object, _parking.Object, _uow.Object,
            NullLogger<CreateSubscriptionCommandHandler>.Instance, _options);

        var act = () => handler.Handle(new CreateSubscriptionCommand(
            UserId, LotId, "Random", null, "51A-99999", "car4", DateTime.UtcNow, 1), CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task RenewAndConfirmSubscription_ShouldExtendEndDateAndReactivate()
    {
        var now = DateTime.UtcNow;
        var (sub, initialOrder) = MonthlySubscription.CreatePending(
            UserId, LotId, "Central Lot", SubscriptionPlanType.Random,
            null, null, null, null, "51A-88888", "car4",
            now.AddMonths(-1), 1, PricingTerms.Default.MonthlyFee);
        initialOrder.MarkAsPaid(Guid.NewGuid(), now.AddMonths(-1));
        sub.Activate(now.AddMonths(-1));
        sub.MarkPeriodExpired(now);

        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);
        _parking.Setup(p => p.GetSlotsOfLotAsync(LotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<BookableSlotInfo> { MakeSlot() });
        _subRepo.Setup(r => r.GetBusyFixedSlotIdsAsync(LotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());
        _subRepo.Setup(r => r.CountOverlappingRandomSubscriptionsAsync(LotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), sub.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var renewHandler = new RenewSubscriptionCommandHandler(
            _subRepo.Object, _resRepo.Object, _parking.Object, _uow.Object);
        var orderDto = await renewHandler.Handle(new RenewSubscriptionCommand(sub.Id, UserId, 2), CancellationToken.None);

        orderDto.OrderType.Should().Be("Renewal");
        orderDto.Months.Should().Be(2);
        orderDto.Amount.Should().Be(PricingTerms.Default.MonthlyFee * 2);

        var renewalOrder = sub.Orders.Single(o => o.Id == orderDto.Id);
        _subRepo.Setup(r => r.GetOrderByIdAsync(renewalOrder.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(renewalOrder);

        var confirmHandler = new ConfirmSubscriptionOrderCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object,
            NullLogger<ConfirmSubscriptionOrderCommandHandler>.Instance);

        var updated = await confirmHandler.Handle(
            new ConfirmSubscriptionOrderCommand(renewalOrder.Id, renewalOrder.Amount, Guid.NewGuid()),
            CancellationToken.None);

        updated.Status.Should().Be("Active");
        updated.TotalMonths.Should().Be(3);
        updated.TotalAmount.Should().Be(PricingTerms.Default.MonthlyFee * 3);
    }

    [Fact]
    public async Task CancelAndExpire_ShouldReleaseFixedSlotHold()
    {
        var now = DateTime.UtcNow;
        var (sub, _) = MonthlySubscription.CreatePending(
            UserId, LotId, "Central Lot", SubscriptionPlanType.Fixed,
            Guid.NewGuid(), Guid.NewGuid(), SlotId, "A-01", "51A-11111", "car4",
            now, 1, PricingTerms.Default.MonthlyFee);

        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);

        var cancelHandler = new CancelSubscriptionCommandHandler(_subRepo.Object, _parking.Object, _uow.Object);
        var cancelled = await cancelHandler.Handle(
            new CancelSubscriptionCommand(sub.Id, new LotCaller(UserId, false, false, false)),
            CancellationToken.None);

        cancelled.Status.Should().Be("Cancelled");
        _parking.Verify(p => p.ReleaseSlotHoldAsync(SlotId, sub.Id, It.IsAny<CancellationToken>()), Times.Once);

        // Also test ExpirePendingSubscriptionsCommandHandler
        var (sub2, order2) = MonthlySubscription.CreatePending(
            UserId, LotId, "Central Lot", SubscriptionPlanType.Fixed,
            Guid.NewGuid(), Guid.NewGuid(), SlotId, "A-01", "51A-22222", "car4",
            now.AddMinutes(-20), 1, PricingTerms.Default.MonthlyFee);
        _subRepo.Setup(r => r.GetExpiredPendingOrdersAsync(It.IsAny<DateTime>(), ExpirePendingSubscriptionsCommandHandler.BatchSize, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<SubscriptionOrder> { order2 });
        _subRepo.Setup(r => r.GetExpiredActiveSubscriptionsAsync(It.IsAny<DateTime>(), ExpirePendingSubscriptionsCommandHandler.BatchSize, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<MonthlySubscription>());

        var expireHandler = new ExpirePendingSubscriptionsCommandHandler(_subRepo.Object, _parking.Object, _uow.Object);
        var expiredCount = await expireHandler.Handle(new ExpirePendingSubscriptionsCommand(), CancellationToken.None);

        expiredCount.Should().Be(1);
        sub2.Status.Should().Be(SubscriptionStatus.Expired);
    }

    [Fact]
    public async Task GrpcQueries_ShouldRecognizeSubscriptionOrderAndActiveRandomPass()
    {
        var now = DateTime.UtcNow;
        var (sub, order) = MonthlySubscription.CreatePending(
            UserId, LotId, "Central Lot", SubscriptionPlanType.Random,
            null, null, null, null, "51A-77777", "car4",
            now.AddHours(-1), 1, PricingTerms.Default.MonthlyFee);

        _subRepo.Setup(r => r.GetOrderByIdAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);
        var getGrpcHandler = new GetBookingForGrpcHandler(_resRepo.Object, _subRepo.Object);
        var grpcDto = await getGrpcHandler.Handle(new GetBookingForGrpcQuery(order.Id), CancellationToken.None);

        grpcDto.Should().NotBeNull();
        grpcDto!.ReservationId.Should().Be(order.Id);
        grpcDto.TotalAmount.Should().Be(order.Amount);

        order.MarkAsPaid(Guid.NewGuid(), now);
        sub.Activate(now);
        _subRepo.Setup(r => r.GetActiveForPlateAtLotAsync("51A-77777", LotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var checkInHandler = new CheckActiveBookingForCheckInHandler(_resRepo.Object, _subRepo.Object);
        var checkInDto = await checkInHandler.Handle(new CheckActiveBookingForCheckInQuery("51A-77777", LotId, now), CancellationToken.None);

        checkInDto.Should().NotBeNull();
        checkInDto!.BookingType.Should().Be("Monthly");
        checkInDto.SlotId.Should().Be(Guid.Empty);
    }

    [Fact]
    public async Task StayLookup_ActivePassWinsOverLaterHourlyBooking()
    {
        // A pass in force keeps the stay free; a later hourly booking of the same plate must not be charged against it.
        var now = DateTime.UtcNow;
        var (sub, order) = MonthlySubscription.CreatePending(
            UserId, LotId, "Central Lot", SubscriptionPlanType.Random,
            null, null, null, null, "51A-77777", "car4",
            now.AddHours(-1), 1, PricingTerms.Default.MonthlyFee);
        order.MarkAsPaid(Guid.NewGuid(), now);
        sub.Activate(now);
        _subRepo.Setup(r => r.GetActiveForPlateAtLotAsync("51A-77777", LotId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);

        var dto = await new CheckActiveBookingForCheckInHandler(_resRepo.Object, _subRepo.Object)
            .Handle(new CheckActiveBookingForCheckInQuery("51A-77777", LotId, now, now.AddHours(3)), CancellationToken.None);

        dto!.BookingType.Should().Be("Monthly");
        _resRepo.Verify(r => r.GetConfirmedOverlappingForPlateAsync(
            It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetQuote_ForRandomPlan_ShouldReturnRemainingQuota()
    {
        _parking.Setup(p => p.GetSlotsOfLotAsync(LotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<BookableSlotInfo> { MakeSlot(Guid.NewGuid(), "A-01"), MakeSlot(Guid.NewGuid(), "A-02"), MakeSlot(Guid.NewGuid(), "A-03") });
        _subRepo.Setup(r => r.GetBusyFixedSlotIdsAsync(LotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid> { Guid.NewGuid() });
        _subRepo.Setup(r => r.CountOverlappingRandomSubscriptionsAsync(LotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var handler = new GetSubscriptionQuoteQueryHandler(_parking.Object, _subRepo.Object);
        var quote = await handler.Handle(new GetSubscriptionQuoteQuery(LotId, "Random", DateTime.UtcNow, 2), CancellationToken.None);

        quote.RemainingRandomQuota.Should().Be(1);
        quote.TotalAmount.Should().Be(PricingTerms.Default.MonthlyFee * 2);
    }

    private static (MonthlySubscription Sub, SubscriptionOrder InitialOrder) CreateActivatedSubscription(
        DateTime startDateUtc,
        SubscriptionPlanType planType = SubscriptionPlanType.Fixed)
    {
        var now = DateTime.UtcNow;
        var (sub, order) = MonthlySubscription.CreatePending(
            UserId, LotId, "Central Lot", planType,
            planType == SubscriptionPlanType.Fixed ? Guid.NewGuid() : null,
            planType == SubscriptionPlanType.Fixed ? Guid.NewGuid() : null,
            planType == SubscriptionPlanType.Fixed ? SlotId : null,
            planType == SubscriptionPlanType.Fixed ? "A-01" : null,
            "51A-12345", "car4",
            startDateUtc, 1, PricingTerms.Default.MonthlyFee);
        order.MarkAsPaid(Guid.NewGuid(), now.AddHours(-2));
        sub.Activate(now.AddHours(-2));
        return (sub, order);
    }

    [Fact]
    public async Task CancelActiveSubscription_MoreThanOneHourBeforeStart_ShouldRefund100AndReleaseSlotAndSettle()
    {
        var (sub, order) = CreateActivatedSubscription(DateTime.UtcNow.AddHours(3));
        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);

        var events = new Mock<IBookingEventPublisher>();
        var paymentClient = new Mock<IPaymentStatusClient>();
        paymentClient.Setup(p => p.SettleReservationDepositsAsync(order.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepositSettlementResult(order.Amount, order.Amount, 0, "Wallet"));
        var notifications = new Mock<INotificationSender>();

        var handler = new CancelSubscriptionCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object,
            new LotAccess(_parking.Object), events.Object, paymentClient.Object, notifications.Object);

        var dto = await handler.Handle(
            new CancelSubscriptionCommand(sub.Id, new LotCaller(UserId, false, false, false)),
            CancellationToken.None);

        dto.Status.Should().Be("Cancelled");
        dto.CancellationRefundPercent.Should().Be(100);
        dto.RefundAmount.Should().Be(order.Amount);
        dto.RefundChannel.Should().Be("Wallet");
        sub.CancellationRefundPercent.Should().Be(100);
        _parking.Verify(p => p.ReleaseSlotHoldAsync(SlotId, sub.Id, It.IsAny<CancellationToken>()), Times.Once);
        events.Verify(e => e.RequestRefundAsync(order.Id, 100, It.Is<string>(s => s.Contains(sub.SubscriptionCode)), It.IsAny<CancellationToken>()), Times.Once);
        paymentClient.Verify(p => p.SettleReservationDepositsAsync(order.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        notifications.Verify(n => n.SendAsync(It.Is<NotificationMessage>(m => m.UserId == UserId), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(59)]
    public async Task CancelActiveSubscription_WithinLastHourOutsideCheckInWindow_ShouldRefundZero(int minutesUntilStart)
    {
        var (sub, order) = CreateActivatedSubscription(DateTime.UtcNow.AddMinutes(minutesUntilStart), SubscriptionPlanType.Random);
        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);

        var events = new Mock<IBookingEventPublisher>();
        var paymentClient = new Mock<IPaymentStatusClient>();
        paymentClient.Setup(p => p.SettleReservationDepositsAsync(order.Id, 0, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepositSettlementResult(0, 0, 0, "None"));

        var handler = new CancelSubscriptionCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object,
            new LotAccess(_parking.Object), events.Object, paymentClient.Object);

        var dto = await handler.Handle(
            new CancelSubscriptionCommand(sub.Id, new LotCaller(UserId, false, false, false)),
            CancellationToken.None);

        dto.Status.Should().Be("Cancelled");
        dto.CancellationRefundPercent.Should().Be(0);
        dto.RefundAmount.Should().Be(0);
        dto.RefundChannel.Should().Be("None");
        events.Verify(e => e.RequestRefundAsync(order.Id, 0, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CancelActiveSubscription_AtExactSixtyMinutesBoundary_ShouldRefundZero()
    {
        var (sub, order) = CreateActivatedSubscription(DateTime.UtcNow.AddMinutes(60), SubscriptionPlanType.Random);
        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);

        var paymentClient = new Mock<IPaymentStatusClient>();
        paymentClient.Setup(p => p.SettleReservationDepositsAsync(order.Id, 0, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepositSettlementResult(0, 0, 0, "None"));

        var handler = new CancelSubscriptionCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object,
            new LotAccess(_parking.Object), null, paymentClient.Object);

        var dto = await handler.Handle(
            new CancelSubscriptionCommand(sub.Id, new LotCaller(UserId, false, false, false)),
            CancellationToken.None);

        dto.CancellationRefundPercent.Should().Be(0);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(10)]
    public async Task CancelActiveSubscription_InsideCheckInWindow_ShouldThrowBadRequest(int minutesUntilStart)
    {
        var (sub, _) = CreateActivatedSubscription(DateTime.UtcNow.AddMinutes(minutesUntilStart));
        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);

        var handler = new CancelSubscriptionCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object, new LotAccess(_parking.Object));

        var act = () => handler.Handle(
            new CancelSubscriptionCommand(sub.Id, new LotCaller(UserId, false, false, false)),
            CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_RESERVATION_ALREADY_STARTED);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelActiveSubscription_AlreadyStarted_ShouldThrowForOwnerAndManager(bool asManager)
    {
        var managerId = Guid.NewGuid();
        var (sub, _) = CreateActivatedSubscription(DateTime.UtcNow.AddMinutes(-5));
        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);
        _parking.Setup(p => p.GetLotManagerIdAsync(LotId, It.IsAny<CancellationToken>())).ReturnsAsync(managerId);

        var caller = asManager
            ? new LotCaller(managerId, false, true, false)
            : new LotCaller(UserId, false, false, false);

        var handler = new CancelSubscriptionCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object, new LotAccess(_parking.Object));

        var act = () => handler.Handle(new CancelSubscriptionCommand(sub.Id, caller), CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_RESERVATION_ALREADY_STARTED);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task CancelActiveSubscription_ByAdminOrLotManagerInsideLastHour_ShouldRefund100(bool isAdmin, bool isManager)
    {
        var actorId = Guid.NewGuid();
        var (sub, order) = CreateActivatedSubscription(DateTime.UtcNow.AddMinutes(10));
        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);
        _parking.Setup(p => p.GetLotManagerIdAsync(LotId, It.IsAny<CancellationToken>())).ReturnsAsync(actorId);

        var paymentClient = new Mock<IPaymentStatusClient>();
        paymentClient.Setup(p => p.SettleReservationDepositsAsync(order.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepositSettlementResult(order.Amount, order.Amount, 0, "Wallet"));

        var handler = new CancelSubscriptionCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object,
            new LotAccess(_parking.Object), null, paymentClient.Object);

        var dto = await handler.Handle(
            new CancelSubscriptionCommand(sub.Id, new LotCaller(actorId, isAdmin, isManager, false)),
            CancellationToken.None);

        dto.CancellationRefundPercent.Should().Be(100);
        dto.RefundAmount.Should().Be(order.Amount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelSubscription_ByStaffOrStranger_ShouldThrowNotFound(bool isStaff)
    {
        var (sub, _) = CreateActivatedSubscription(DateTime.UtcNow.AddHours(3));
        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);
        _parking.Setup(p => p.IsStaffOnDutyAsync(It.IsAny<Guid>(), LotId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var handler = new CancelSubscriptionCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object, new LotAccess(_parking.Object));

        var act = () => handler.Handle(
            new CancelSubscriptionCommand(sub.Id, new LotCaller(Guid.NewGuid(), false, false, isStaff)),
            CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task CancelActiveSubscription_WithPaidRenewalOrder_ShouldSettleAllPaidOrdersAndAggregateChannels()
    {
        var (sub, initialOrder) = CreateActivatedSubscription(DateTime.UtcNow.AddHours(4));
        var renewalOrder = sub.CreateRenewalOrder(2, PricingTerms.Default.MonthlyFee, DateTime.UtcNow);
        renewalOrder.MarkAsPaid(Guid.NewGuid(), DateTime.UtcNow);
        sub.ApplyRenewal(renewalOrder.Months, renewalOrder.NewEndDate, renewalOrder.Amount, DateTime.UtcNow);

        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);

        var paymentClient = new Mock<IPaymentStatusClient>();
        paymentClient.Setup(p => p.SettleReservationDepositsAsync(initialOrder.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepositSettlementResult(initialOrder.Amount, initialOrder.Amount, 0, "Wallet"));
        paymentClient.Setup(p => p.SettleReservationDepositsAsync(renewalOrder.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepositSettlementResult(renewalOrder.Amount, 0, renewalOrder.Amount, "CashCounter"));

        var handler = new CancelSubscriptionCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object,
            new LotAccess(_parking.Object), null, paymentClient.Object);

        var dto = await handler.Handle(
            new CancelSubscriptionCommand(sub.Id, new LotCaller(UserId, false, false, false)),
            CancellationToken.None);

        dto.RefundAmount.Should().Be(initialOrder.Amount + renewalOrder.Amount);
        dto.RefundChannel.Should().Be("WalletAndCash");
    }

    [Fact]
    public async Task CancelPendingSubscription_ShouldAlwaysRequest100PercentRefundForConcurrentPayment()
    {
        var (sub, order) = MonthlySubscription.CreatePending(
            UserId, LotId, "Central Lot", SubscriptionPlanType.Random,
            null, null, null, null, "51A-55555", "car4",
            DateTime.UtcNow.AddMinutes(5), 1, PricingTerms.Default.MonthlyFee);
        _subRepo.Setup(r => r.GetByIdAsync(sub.Id, It.IsAny<CancellationToken>())).ReturnsAsync(sub);

        var events = new Mock<IBookingEventPublisher>();
        var paymentClient = new Mock<IPaymentStatusClient>();
        paymentClient.Setup(p => p.SettleReservationDepositsAsync(order.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepositSettlementResult(order.Amount, order.Amount, 0, "Wallet"));

        var handler = new CancelSubscriptionCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object,
            new LotAccess(_parking.Object), events.Object, paymentClient.Object);

        var dto = await handler.Handle(
            new CancelSubscriptionCommand(sub.Id, new LotCaller(UserId, false, false, false)),
            CancellationToken.None);

        dto.CancellationRefundPercent.Should().Be(100);
        dto.RefundAmount.Should().Be(order.Amount);
        dto.RefundChannel.Should().Be("Wallet");
        events.Verify(e => e.RequestRefundAsync(order.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetBookingForGrpc_ShouldMapPaidAndCancelledSubscriptionOrdersCorrectly()
    {
        var now = DateTime.UtcNow;
        var (sub, order) = CreateActivatedSubscription(now.AddHours(3));
        _subRepo.Setup(r => r.GetOrderByIdAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var handler = new GetBookingForGrpcHandler(_resRepo.Object, _subRepo.Object);
        var activeGrpc = await handler.Handle(new GetBookingForGrpcQuery(order.Id), CancellationToken.None);

        activeGrpc.Should().NotBeNull();
        activeGrpc!.Status.Should().Be("Confirmed");

        sub.Cancel(now, "Late cancel", 0);
        var cancelledGrpc = await handler.Handle(new GetBookingForGrpcQuery(order.Id), CancellationToken.None);

        cancelledGrpc.Should().NotBeNull();
        cancelledGrpc!.Status.Should().Be("Cancelled");
        cancelledGrpc.CancelledAt.Should().Be(sub.CancelledAt);
        cancelledGrpc.CancellationRefundPercent.Should().Be(0);
    }

    [Fact]
    public async Task ExpirePendingSubscriptions_ShouldRequestRefundAndSettleExpiredOrders()
    {
        var (_, order) = MonthlySubscription.CreatePending(
            UserId, LotId, "Central Lot", SubscriptionPlanType.Random,
            null, null, null, null, "51A-44444", "car4",
            DateTime.UtcNow.AddMinutes(-20), 1, PricingTerms.Default.MonthlyFee);
        _subRepo.Setup(r => r.GetExpiredPendingOrdersAsync(It.IsAny<DateTime>(), ExpirePendingSubscriptionsCommandHandler.BatchSize, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<SubscriptionOrder> { order });
        _subRepo.Setup(r => r.GetExpiredActiveSubscriptionsAsync(It.IsAny<DateTime>(), ExpirePendingSubscriptionsCommandHandler.BatchSize, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<MonthlySubscription>());

        var events = new Mock<IBookingEventPublisher>();
        var paymentClient = new Mock<IPaymentStatusClient>();
        var handler = new ExpirePendingSubscriptionsCommandHandler(
            _subRepo.Object, _parking.Object, _uow.Object, events.Object, paymentClient.Object);

        await handler.Handle(new ExpirePendingSubscriptionsCommand(), CancellationToken.None);

        events.Verify(e => e.RequestRefundAsync(order.Id, 100, It.Is<string>(r => r.Contains(order.OrderCode)), It.IsAny<CancellationToken>()), Times.Once);
        paymentClient.Verify(p => p.SettleReservationDepositsAsync(order.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PaymentSucceededConsumer_WhenMonthlySubscriptionConfirmAndReject_ShouldDispatchConfirmOrRefund()
    {
        var orderId = Guid.NewGuid();
        var sender = new Mock<ISender>();
        var events = new Mock<IBookingEventPublisher>();
        var payments = new Mock<IPaymentStatusClient>();
        var consumer = new PaymentSucceededReservationConsumer(
            sender.Object, NullLogger<PaymentSucceededReservationConsumer>.Instance, events.Object, payments.Object);

        var confirmCtx = new Mock<ConsumeContext<PaymentSucceededEvent>>();
        confirmCtx.SetupGet(c => c.Message).Returns(new PaymentSucceededEvent(
            Guid.NewGuid(), "TXN-SUB-1", orderId.ToString(), UserId, 1_500_000m, "PayOs", "MonthlySubscription", DateTime.UtcNow));
        confirmCtx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await consumer.Consume(confirmCtx.Object);

        sender.Verify(s => s.Send(
            It.Is<ConfirmSubscriptionOrderCommand>(c => c.OrderId == orderId && c.PaidAmount == 1_500_000),
            It.IsAny<CancellationToken>()), Times.Once);

        sender.Setup(s => s.Send(It.IsAny<ConfirmSubscriptionOrderCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BusinessRuleException(ErrorCodes.MSG_RESERVATION_NOT_PENDING, ErrorCodes.CODE_RESERVATION_NOT_PENDING));

        await consumer.Consume(confirmCtx.Object);

        events.Verify(e => e.RequestRefundAsync(orderId, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        payments.Verify(p => p.SettleReservationDepositsAsync(orderId, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateSubscription_WithNullPlanType_ShouldDefaultToRandom()
    {
        _parking.Setup(p => p.GetSlotsOfLotAsync(LotId, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<BookableSlotInfo> { MakeSlot(Guid.NewGuid(), "A-01") });
        _subRepo.Setup(r => r.GetBusyFixedSlotIdsAsync(LotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<Guid>());
        _subRepo.Setup(r => r.CountOverlappingRandomSubscriptionsAsync(LotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var handler = new CreateSubscriptionCommandHandler(
            _subRepo.Object, _resRepo.Object, _parking.Object, _uow.Object,
            NullLogger<CreateSubscriptionCommandHandler>.Instance, _options);

        var start = DateTime.UtcNow.AddMinutes(5);
        var dto = await handler.Handle(new CreateSubscriptionCommand(
            UserId, LotId, null, null, "51A-12345", "car4", start, 1), CancellationToken.None);

        dto.PlanType.Should().Be("Random");
        dto.SlotId.Should().BeNull();
    }

    /// <summary>
    /// Verifies that <see cref="ExpirePendingSubscriptionsCommandHandler"/> processes expired pending holds
    /// in bounded batches of 0, 1, and 101 rows, saving each batch and looping until exhausted.
    /// </summary>
    /// <param name="totalExpiredHolds">Total number of expired pending order holds across batches.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(101)]
    public async Task ExpirePendingSubscriptions_ProcessesHoldsInBatches(int totalExpiredHolds)
    {
        var allOrders = Enumerable.Range(0, totalExpiredHolds)
            .Select(i => MonthlySubscription.CreatePending(
                UserId, LotId, "Central Lot", SubscriptionPlanType.Random,
                null, null, null, null, $"51A{10000 + i}", "car4",
                DateTime.UtcNow.AddMinutes(-20), 1, PricingTerms.Default.MonthlyFee).InitialOrder)
            .ToList();

        var batchSize = ExpirePendingSubscriptionsCommandHandler.BatchSize;
        var pendingQueue = new Queue<SubscriptionOrder>(allOrders);

        var subRepo = new Mock<IMonthlySubscriptionRepository>();
        subRepo.Setup(r => r.GetExpiredPendingOrdersAsync(It.IsAny<DateTime>(), batchSize, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                var batch = new List<SubscriptionOrder>(Math.Min(batchSize, pendingQueue.Count));
                while (batch.Count < batchSize && pendingQueue.Count > 0)
                {
                    batch.Add(pendingQueue.Dequeue());
                }
                return batch;
            });
        subRepo.Setup(r => r.GetExpiredActiveSubscriptionsAsync(It.IsAny<DateTime>(), batchSize, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<MonthlySubscription>());

        var uow = new Mock<IUnitOfWork>();
        var handler = new ExpirePendingSubscriptionsCommandHandler(subRepo.Object, _parking.Object, uow.Object);

        var processed = await handler.Handle(new ExpirePendingSubscriptionsCommand(), CancellationToken.None);

        processed.Should().Be(totalExpiredHolds);
        allOrders.Where(o => o.Status != SubscriptionOrderStatus.Expired).Should().BeEmpty();

        var expectedOrderQueries = totalExpiredHolds switch
        {
            0 => 1,
            1 => 1,
            _ => 2
        };
        var expectedSaves = totalExpiredHolds == 0 ? 0 : expectedOrderQueries;
        subRepo.Verify(r => r.GetExpiredPendingOrdersAsync(It.IsAny<DateTime>(), batchSize, It.IsAny<CancellationToken>()), Times.Exactly(expectedOrderQueries));
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(expectedSaves));
    }
}
