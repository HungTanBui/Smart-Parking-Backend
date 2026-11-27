using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.CreateSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.RenewSubscription;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetMySubscriptions;
using SmartParking.Booking.Application.Features.Subscriptions.Queries.GetSubscriptionQuote;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Tests.Application;

public class SubscriptionEdgeCaseTests
{
    /// <summary>Checks renewal accepts 1 to 12 months and reports the months field otherwise.</summary>
    /// <param name="months">The duration.</param>
    /// <param name="valid">Whether the month range is valid.</param>
    [Theory]
    [InlineData(0, false)]
    [InlineData(13, false)]
    [InlineData(1, true)]
    [InlineData(12, true)]
    public void RenewValidator_MonthBoundary_RejectsOutOfRangeMonths(int months, bool valid)
    {
        var result = new RenewSubscriptionCommandValidator().Validate(new RenewSubscriptionCommand(Guid.NewGuid(), Guid.NewGuid(), months));

        result.IsValid.Should().Be(valid);
        if (!valid) result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(RenewSubscriptionCommand.Months));
    }

    /// <summary>Checks renewal requires both the subscription and the owner.</summary>
    [Fact]
    public void RenewValidator_EmptyIds_ReportsSubscriptionAndUser()
    {
        var result = new RenewSubscriptionCommandValidator().Validate(new RenewSubscriptionCommand(Guid.Empty, Guid.Empty, 1));

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(["SubscriptionId", "UserId"]);
    }

    /// <summary>Checks invalid subscription inputs report the relevant field.</summary>
    /// <param name="field">The invalid field.</param>
    /// <returns>The validation assertion task.</returns>
    [Theory]
    [InlineData("UserId")]
    [InlineData("ParkingLotId")]
    [InlineData("PlanType")]
    [InlineData("SlotId")]
    [InlineData("PlateNumber")]
    [InlineData("Months")]
    [InlineData("StartDate")]
    public async Task Validate_InvalidField_ReturnsFieldError(string field)
    {
        var command = new CreateSubscriptionCommand(Guid.NewGuid(), Guid.NewGuid(), "Fixed", Guid.NewGuid(), "51A12345", "car4", DateTime.UtcNow.AddHours(1), 1);
        command = field switch
        {
            "UserId" => command with { UserId = Guid.Empty },
            "ParkingLotId" => command with { ParkingLotId = Guid.Empty },
            "PlanType" => command with { PlanType = "unknown" },
            "SlotId" => command with { SlotId = null },
            "PlateNumber" => command with { PlateNumber = new string('A', 21) },
            "Months" => command with { Months = 13 },
            _ => command with { StartDate = DateTime.UtcNow.AddHours(-1) }
        };
        var result = await new CreateSubscriptionCommandValidator().ValidateAsync(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == field);
    }

    /// <summary>Checks plan comparison and inclusive month boundaries.</summary>
    /// <param name="plan">The requested plan.</param>
    /// <param name="months">The requested duration.</param>
    /// <returns>The validation assertion task.</returns>
    [Theory]
    [InlineData("random", 1)]
    [InlineData("RANDOM", 12)]
    [InlineData("fixed", 12)]
    public async Task Validate_ValidPlanAndMonthBoundary_AcceptsCommand(string plan, int months)
    {
        var command = new CreateSubscriptionCommand(Guid.NewGuid(), Guid.NewGuid(), plan, plan == "fixed" ? Guid.NewGuid() : null, "51A12345", null, DateTime.UtcNow.AddHours(1), months);
        (await new CreateSubscriptionCommandValidator().ValidateAsync(command)).IsValid.Should().BeTrue();
    }

    /// <summary>Checks clamped paging and ownership filters reach the repository and entities are mapped.</summary>
    /// <param name="page">The requested page.</param>
    /// <param name="size">The requested size.</param>
    /// <param name="expectedPage">The clamped page.</param>
    /// <param name="expectedSize">The clamped size.</param>
    /// <returns>The query assertion task.</returns>
    [Theory]
    [InlineData(-1, 0, 1, 1)]
    [InlineData(3, 99, 3, 50)]
    [InlineData(2, 10, 2, 10)]
    public async Task GetMySubscriptions_InvalidPaging_ClampsRepositoryArguments(int page, int size, int expectedPage, int expectedSize)
    {
        var user = Guid.NewGuid();
        var (subscription, _) = MonthlySubscription.CreatePending(user, Guid.NewGuid(), "Lot", SubscriptionPlanType.Random, null, null, null, null, "51a12345", "car4", DateTime.UtcNow, 2, 100);
        using var cts = new CancellationTokenSource();
        var repo = new Mock<IMonthlySubscriptionRepository>(MockBehavior.Strict);
        repo.Setup(r => r.GetByUserIdAsync(user, SubscriptionStatus.Pending, expectedPage, expectedSize, cts.Token))
            .ReturnsAsync(((IReadOnlyList<MonthlySubscription>)[subscription], 17));
        var result = await new GetMySubscriptionsQueryHandler(repo.Object).Handle(new(user, page, size, SubscriptionStatus.Pending), cts.Token);
        result.Items.Should().ContainSingle().Which.Id.Should().Be(subscription.Id);
        result.Items[0].PlateNumber.Should().Be("51A12345");
        result.Page.Should().Be(expectedPage);
        result.PageSize.Should().Be(expectedSize);
        result.TotalCount.Should().Be(17);
        repo.VerifyAll();
    }

    /// <summary>Checks empty subscription lists return no fabricated rows.</summary>
    /// <returns>The query assertion task.</returns>
    [Fact]
    public async Task GetMySubscriptions_NoMatches_ReturnsEmptyItems()
    {
        var repo = new Mock<IMonthlySubscriptionRepository>();
        repo.Setup(r => r.GetByUserIdAsync(It.IsAny<Guid>(), null, 1, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(((IReadOnlyList<MonthlySubscription>)[], 0));
        (await new GetMySubscriptionsQueryHandler(repo.Object).Handle(new(Guid.NewGuid()), default)).Items.Should().BeEmpty();
    }

    /// <summary>Checks random quota excludes inactive and unavailable slots and cannot be negative.</summary>
    /// <param name="randomCount">Existing random subscriptions.</param>
    /// <param name="expectedQuota">The expected free quota.</param>
    /// <returns>The quote assertion task.</returns>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(8, 0)]
    public async Task Quote_RandomPlan_FiltersCapacityAndClampsQuota(int randomCount, int expectedQuota)
    {
        var lot = Guid.NewGuid();
        var start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var gateway = new Mock<IParkingSlotGateway>();
        var repo = new Mock<IMonthlySubscriptionRepository>();
        gateway.Setup(g => g.GetLotPricingAsync(lot, It.IsAny<CancellationToken>())).ReturnsAsync(PricingTerms.Default);
        var slots = new[] { (true, "Available"), (true, "Occupied"), (true, "maintenance"), (true, "UNAVAILABLE"), (false, "Available") }
            .Select(x => new BookableSlotInfo(Guid.NewGuid(), "A1", Guid.NewGuid(), 1, Guid.NewGuid(), "A", "car4", x.Item2, lot, "Lot", x.Item1, true, "")).ToList();
        gateway.Setup(g => g.GetSlotsOfLotAsync(lot, null, It.IsAny<CancellationToken>())).ReturnsAsync(slots);
        repo.Setup(r => r.GetBusyFixedSlotIdsAsync(lot, start, start.AddMonths(2), It.IsAny<CancellationToken>())).ReturnsAsync(new HashSet<Guid> { slots[0].SlotId });
        repo.Setup(r => r.CountOverlappingRandomSubscriptionsAsync(lot, start, start.AddMonths(2), null, It.IsAny<CancellationToken>())).ReturnsAsync(randomCount);
        var result = await new GetSubscriptionQuoteQueryHandler(gateway.Object, repo.Object).Handle(new(lot, "rAnDoM", start, 2), default);
        result.RemainingRandomQuota.Should().Be(expectedQuota);
        result.TotalAmount.Should().Be(2 * PricingTerms.Default.MonthlyFee);
        result.EndDate.Should().Be(start.AddMonths(2));
        repo.VerifyAll();
    }

    /// <summary>Checks malformed quote plans and durations are rejected.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="months">The duration.</param>
    /// <param name="valid">Whether the query is valid.</param>
    [Theory]
    [InlineData("", 1, false)]
    [InlineData("other", 1, false)]
    [InlineData("Fixed", 0, false)]
    [InlineData("Random", 13, false)]
    [InlineData("fixed", 1, true)]
    [InlineData("RANDOM", 12, true)]
    public void QuoteValidator_InvalidInput_ReportsErrors(string plan, int months, bool valid)
    {
        new GetSubscriptionQuoteQueryValidator().Validate(new GetSubscriptionQuoteQuery(Guid.NewGuid(), plan, DateTime.UtcNow, months)).IsValid.Should().Be(valid);
    }
}
