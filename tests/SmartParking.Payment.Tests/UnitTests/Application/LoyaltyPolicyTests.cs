using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Wallet.Commands.RedeemLoyaltyPoints;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltyHistory;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltySummary;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Domain.Services;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class LoyaltyPolicyTests
{
    [Theory]
    [InlineData(0, LoyaltyTier.Standard)]
    [InlineData(499, LoyaltyTier.Standard)]
    [InlineData(500, LoyaltyTier.Silver)]
    [InlineData(999, LoyaltyTier.Silver)]
    [InlineData(1000, LoyaltyTier.Gold)]
    [InlineData(1999, LoyaltyTier.Gold)]
    [InlineData(2000, LoyaltyTier.Premium)]
    public void CalculateTier_ShouldMatchThresholds(int lifetimePoints, LoyaltyTier expectedTier)
    {
        LoyaltyPolicyCalculator.CalculateTier(lifetimePoints).Should().Be(expectedTier);
    }

    [Theory]
    [InlineData(50_000, LoyaltyTier.Standard, PaymentType.SessionFee, 5)]
    [InlineData(1_600_000, LoyaltyTier.Standard, PaymentType.MonthlySubscription, 160)]
    [InlineData(100_000, LoyaltyTier.Silver, PaymentType.BookingDeposit, 12)]
    [InlineData(100_000, LoyaltyTier.Gold, PaymentType.SessionFee, 15)]
    [InlineData(100_000, LoyaltyTier.Premium, PaymentType.MonthlySubscription, 20)]
    [InlineData(500_000, LoyaltyTier.Premium, PaymentType.WalletTopup, 0)]
    [InlineData(9_000, LoyaltyTier.Standard, PaymentType.SessionFee, 0)]
    public void CalculateEarnedPoints_ShouldApplyRateMultiplierAndEligibility(
        decimal amount, LoyaltyTier tier, PaymentType type, int expected)
    {
        LoyaltyPolicyCalculator.CalculateEarnedPoints(amount, tier, type).Should().Be(expected);
    }

    [Fact]
    public async Task AwardForPaymentAsync_ShouldCreditPointsIdempotently()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        var payment = PaymentTransaction.Create("TXN-1", 1_600_000m, "Vé tháng", PaymentMethod.Wallet, PaymentType.MonthlySubscription, "ORD-1", userId);

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        loyaltyRepo.SetupSequence(r => r.ExistsByReferenceAsync(payment.Id.ToString(), LoyaltyTransactionType.Earn, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false)
            .ReturnsAsync(true);

        var svc = new LoyaltyAwardService(walletRepo.Object, loyaltyRepo.Object, NullLogger<LoyaltyAwardService>.Instance);

        var awardedFirst = await svc.AwardForPaymentAsync(payment);
        var awardedSecond = await svc.AwardForPaymentAsync(payment);

        awardedFirst.Should().Be(160);
        awardedSecond.Should().Be(0);
        wallet.LoyaltyPoints.Should().Be(160);
        wallet.LifetimeLoyaltyPoints.Should().Be(160);
        loyaltyRepo.Verify(r => r.AddAsync(It.IsAny<LoyaltyTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RedeemLoyaltyPoints_ShouldCreditWalletWithoutLoweringTier()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, 50_000m);
        wallet.EarnLoyaltyPoints(600); // Silver tier (>= 500)

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new RedeemLoyaltyPointsCommandHandler(walletRepo.Object, loyaltyRepo.Object, uow.Object);
        var res = await handler.Handle(new RedeemLoyaltyPointsCommand(userId, 200), CancellationToken.None);

        res.RedeemedPoints.Should().Be(200);
        res.AddedBonusVnd.Should().Be(20_000m);
        res.RemainingPoints.Should().Be(400);
        res.LifetimePoints.Should().Be(600);
        res.Tier.Should().Be("Silver");
        res.NewWalletBalance.Should().Be(70_000m);
    }

    [Fact]
    public async Task RedeemLoyaltyPoints_WhenInsufficient_ShouldThrowBadRequest()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.EarnLoyaltyPoints(100);

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        var uow = new Mock<IUnitOfWork>();

        var handler = new RedeemLoyaltyPointsCommandHandler(walletRepo.Object, loyaltyRepo.Object, uow.Object);
        var act = () => handler.Handle(new RedeemLoyaltyPointsCommand(userId, 200), CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task GetLoyaltySummaryAndHistory_ShouldReturnExpectedData()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.EarnLoyaltyPoints(1100); // Gold

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var uow = new Mock<IUnitOfWork>();

        var summary = await new GetLoyaltySummaryQueryHandler(walletRepo.Object, uow.Object)
            .Handle(new GetLoyaltySummaryQuery(userId), CancellationToken.None);

        summary.Tier.Should().Be("Gold");
        summary.NextTier.Should().Be("Premium");
        summary.NextTierTargetPoints.Should().Be(2000);
        summary.TierMultiplier.Should().Be(1.5m);

        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        var tx = LoyaltyTransaction.Create(wallet.Id, userId, LoyaltyTransactionType.Earn, 110, 1100, 1100, 1_100_000m, "Test");
        loyaltyRepo.Setup(r => r.GetPagedByUserIdAsync(userId, 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync((new List<LoyaltyTransaction> { tx }, 1));

        var history = await new GetLoyaltyHistoryQueryHandler(loyaltyRepo.Object)
            .Handle(new GetLoyaltyHistoryQuery(userId, 1, 20), CancellationToken.None);

        history.TotalCount.Should().Be(1);
        history.Items.Should().HaveCount(1);
    }
}
