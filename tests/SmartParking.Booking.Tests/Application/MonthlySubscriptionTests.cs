using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Options;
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
    public async Task CreateFixedSubscription_ShouldHoldSlotAndCalculateTotalAmount()
    {
        _parking.Setup(p => p.GetBookableSlotAsync(SlotId, LotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakeSlot());
        _parking.Setup(p => p.HoldSlotAsync(SlotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), UserId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "Held", "A-01", Guid.NewGuid(), Guid.NewGuid()));

        var handler = new CreateSubscriptionCommandHandler(
            _subRepo.Object, _resRepo.Object, _parking.Object, _uow.Object,
            NullLogger<CreateSubscriptionCommandHandler>.Instance, _options);

        var start = DateTime.UtcNow.AddMinutes(5);
        var dto = await handler.Handle(new CreateSubscriptionCommand(
            UserId, LotId, "Fixed", SlotId, "51a-12345", "car4", start, 3), CancellationToken.None);

        dto.PlanType.Should().Be("Fixed");
        dto.SlotId.Should().Be(SlotId);
        dto.SlotCode.Should().Be("A-01");
        dto.TotalMonths.Should().Be(3);
        dto.MonthlyFee.Should().Be(PricingTerms.Default.MonthlyFee);
        dto.TotalAmount.Should().Be(PricingTerms.Default.MonthlyFee * 3);
        dto.Status.Should().Be("Pending");
        dto.PendingOrderId.Should().NotBeNull();
        _parking.Verify(p => p.HoldSlotAsync(SlotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), UserId, "51A-12345", It.IsAny<CancellationToken>()), Times.Once);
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
        var cancelled = await cancelHandler.Handle(new CancelSubscriptionCommand(sub.Id, UserId), CancellationToken.None);

        cancelled.Status.Should().Be("Cancelled");
        _parking.Verify(p => p.ReleaseSlotHoldAsync(SlotId, sub.Id, It.IsAny<CancellationToken>()), Times.Once);

        // Also test ExpirePendingSubscriptionsCommandHandler
        var (sub2, order2) = MonthlySubscription.CreatePending(
            UserId, LotId, "Central Lot", SubscriptionPlanType.Fixed,
            Guid.NewGuid(), Guid.NewGuid(), SlotId, "A-01", "51A-22222", "car4",
            now.AddMinutes(-20), 1, PricingTerms.Default.MonthlyFee);
        _subRepo.Setup(r => r.GetExpiredPendingOrdersAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<SubscriptionOrder> { order2 });
        _subRepo.Setup(r => r.GetExpiredActiveSubscriptionsAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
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

    [Theory]
    [InlineData("gas/oil", false)]
    [InlineData("ev", true)]
    [InlineData("hybrid", true)]
    public async Task CreateFixedEvSubscription_RejectsGasAndAllowsEvOrHybrid(string engineType, bool expectedAllowed)
    {
        var evSlot = new BookableSlotInfo(
            SlotId, "EV-01", Guid.NewGuid(), 0, Guid.NewGuid(), "Zone EV", "EV", "Available",
            LotId, "Central Lot", IsActive: true, IsBookable: true, Reason: string.Empty);

        var vehicleClient = new Mock<IVehicleOwnershipClient>();
        vehicleClient.Setup(v => v.GetEngineTypeByPlateAsync("51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(engineType);

        _parking.Setup(p => p.GetBookableSlotAsync(SlotId, LotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(evSlot);
        _parking.Setup(p => p.HoldSlotAsync(SlotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), UserId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "Held", "EV-01", evSlot.FloorId, evSlot.ZoneId));

        var handler = new CreateSubscriptionCommandHandler(
            _subRepo.Object, _resRepo.Object, _parking.Object, _uow.Object,
            NullLogger<CreateSubscriptionCommandHandler>.Instance, _options, vehicleClient.Object);

        var start = DateTime.UtcNow.AddMinutes(5);
        var cmd = new CreateSubscriptionCommand(UserId, LotId, "Fixed", SlotId, "51A-12345", engineType, start, 1);

        if (expectedAllowed)
        {
            var dto = await handler.Handle(cmd, CancellationToken.None);
            dto.SlotCode.Should().Be("EV-01");
        }
        else
        {
            var act = () => handler.Handle(cmd, CancellationToken.None);
            var ex = (await act.Should().ThrowAsync<BusinessRuleException>()).Which;
            ex.ErrorCode.Should().Be(SmartParking.Booking.Application.Common.Constants.ErrorCodes.CODE_VEHICLE_SLOT_TYPE_MISMATCH);
        }
    }
}
