using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Wallet.Commands.MarkLoyaltyVoucherUsed;
using SmartParking.Payment.Application.Features.Wallet.Commands.RedeemLoyaltyPoints;
using SmartParking.Payment.Application.Features.Wallet.Commands.RedeemLoyaltyVoucher;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltyHistory;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltySummary;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltyVouchers;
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

    [Theory]
    [InlineData(5000, "VOUCHER_5K", 50, 15000, "SP5K-")]
    [InlineData(10000, "VOUCHER_10K", 100, 30000, "SP10K-")]
    [InlineData(20000, "VOUCHER_20K", 200, 50000, "SP20K-")]
    public async Task RedeemLoyaltyVoucher_ShouldDeductPointsIssueVoucherAndPreserveGoldTier(
        decimal voucherAmount,
        string tierKey,
        int expectedCost,
        decimal expectedMinOrder,
        string expectedPrefix)
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, 50_000m);
        wallet.EarnLoyaltyPoints(1250); // Gold tier

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new RedeemLoyaltyVoucherCommandHandler(walletRepo.Object, loyaltyRepo.Object, uow.Object);
        var res = await handler.Handle(new RedeemLoyaltyVoucherCommand(userId, voucherAmount, tierKey), CancellationToken.None);

        res.RedeemedPoints.Should().Be(expectedCost);
        res.RemainingPoints.Should().Be(1250 - expectedCost);
        res.LifetimePoints.Should().Be(1250);
        res.Tier.Should().Be("Gold");
        wallet.Balance.Should().Be(50_000m); // Does not credit cash into wallet
        res.Voucher.Code.Should().StartWith(expectedPrefix);
        res.Voucher.DiscountAmount.Should().Be(voucherAmount);
        res.Voucher.MinOrderAmount.Should().Be(expectedMinOrder);
        res.Voucher.Status.Should().Be("available");
        loyaltyRepo.Verify(r => r.AddVoucherAsync(It.IsAny<LoyaltyVoucher>(), It.IsAny<CancellationToken>()), Times.Once);
        loyaltyRepo.Verify(r => r.AddAsync(It.IsAny<LoyaltyTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RedeemLoyaltyVoucher_WhenInsufficientPoints_ShouldThrowBadRequest()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.EarnLoyaltyPoints(65);

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        var uow = new Mock<IUnitOfWork>();

        var handler = new RedeemLoyaltyVoucherCommandHandler(walletRepo.Object, loyaltyRepo.Object, uow.Object);
        var act = () => handler.Handle(new RedeemLoyaltyVoucherCommand(userId, 20000m, "VOUCHER_20K"), CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task MarkLoyaltyVoucherUsed_ShouldTransitionAvailableVoucherToUsed()
    {
        var userId = Guid.NewGuid();
        var voucher = LoyaltyVoucher.Create(
            Guid.NewGuid(),
            userId,
            "SP20K-TEST01",
            "Voucher giảm 20.000 ₫",
            "Test",
            20_000m,
            50_000m,
            200);

        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        loyaltyRepo.Setup(r => r.GetVoucherByCodeAsync(userId, "SP20K-TEST01", It.IsAny<CancellationToken>()))
            .ReturnsAsync(voucher);
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new MarkLoyaltyVoucherUsedCommandHandler(loyaltyRepo.Object, uow.Object);
        var dto = await handler.Handle(new MarkLoyaltyVoucherUsedCommand(userId, "SP20K-TEST01", "BK-001"), CancellationToken.None);

        dto.Status.Should().Be("used");
        dto.UsedAt.Should().NotBeNull();
    }

    /// <summary>
    /// Verifies that reusing an already-used voucher fails with HTTP 400 (<see cref="BadRequestException"/>)
    /// and does not persist any changes.
    /// </summary>
    [Fact]
    public async Task MarkLoyaltyVoucherUsed_WhenUsedTwice_ThrowsBadRequest400()
    {
        var userId = Guid.NewGuid();
        var voucher = LoyaltyVoucher.Create(
            Guid.NewGuid(),
            userId,
            "SP20K-TEST02",
            "Voucher giảm 20.000 ₫",
            "Test",
            20_000m,
            50_000m,
            200);

        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        loyaltyRepo.Setup(r => r.GetVoucherByCodeAsync(userId, "SP20K-TEST02", It.IsAny<CancellationToken>()))
            .ReturnsAsync(voucher);
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var handler = new MarkLoyaltyVoucherUsedCommandHandler(loyaltyRepo.Object, uow.Object);

        await handler.Handle(new MarkLoyaltyVoucherUsedCommand(userId, "SP20K-TEST02", "BK-001"), CancellationToken.None);
        var secondAttempt = () => handler.Handle(new MarkLoyaltyVoucherUsedCommand(userId, "SP20K-TEST02", "BK-002"), CancellationToken.None);

        var ex = (await secondAttempt.Should().ThrowAsync<BadRequestException>()).Which;
        ex.ErrorCode.Should().Be("VOUCHER_ALREADY_USED");
        voucher.UsedReferenceId.Should().Be("BK-001");
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that an expired or boundary-expired voucher cannot be consumed and returns 400.
    /// </summary>
    /// <param name="secondsPastExpiry">Seconds elapsed at or past expiration.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public async Task MarkLoyaltyVoucherUsed_WhenExpiredOrAtExactExpiry_ThrowsBadRequest400(int secondsPastExpiry)
    {
        var userId = Guid.NewGuid();
        var createdAt = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var voucher = LoyaltyVoucher.Create(
            Guid.NewGuid(),
            userId,
            "SP10K-EXP01",
            "Voucher giảm 10.000 ₫",
            "Test",
            10_000m,
            30_000m,
            100,
            validityDays: 1,
            utcNow: createdAt);

        var clock = new FixedClock(new DateTimeOffset(voucher.ExpiresAt.AddSeconds(secondsPastExpiry), TimeSpan.Zero));
        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        loyaltyRepo.Setup(r => r.GetVoucherByCodeAsync(userId, "SP10K-EXP01", It.IsAny<CancellationToken>()))
            .ReturnsAsync(voucher);
        var uow = new Mock<IUnitOfWork>();

        var handler = new MarkLoyaltyVoucherUsedCommandHandler(loyaltyRepo.Object, uow.Object, clock);
        var act = () => handler.Handle(new MarkLoyaltyVoucherUsedCommand(userId, "SP10K-EXP01", "BK-EXP"), CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BadRequestException>()).Which;
        ex.ErrorCode.Should().Be("VOUCHER_EXPIRED");
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that a voucher owned by another user is rejected with 404.
    /// </summary>
    [Fact]
    public async Task MarkLoyaltyVoucherUsed_WhenOwnedByAnotherUser_ThrowsNotFound()
    {
        var ownerId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var voucher = LoyaltyVoucher.Create(
            Guid.NewGuid(),
            ownerId,
            "SP5K-OWN01",
            "Voucher giảm 5.000 ₫",
            "Test",
            5_000m,
            15_000m,
            50);

        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        loyaltyRepo.Setup(r => r.GetVoucherByCodeAsync(otherUserId, "SP5K-OWN01", It.IsAny<CancellationToken>()))
            .ReturnsAsync(voucher);
        var uow = new Mock<IUnitOfWork>();

        var handler = new MarkLoyaltyVoucherUsedCommandHandler(loyaltyRepo.Object, uow.Object);
        var act = () => handler.Handle(new MarkLoyaltyVoucherUsedCommand(otherUserId, "SP5K-OWN01", "BK-OTHER"), CancellationToken.None);

        (await act.Should().ThrowAsync<NotFoundException>()).Which.ErrorCode.Should().Be("VOUCHER_NOT_FOUND");
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
