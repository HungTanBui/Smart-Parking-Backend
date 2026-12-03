using FluentAssertions;
using Moq;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Wallet.Commands.RedeemLoyaltyVoucher;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetLoyaltyVouchers;
using SmartParking.Payment.Application.Features.Wallet.Queries.ValidateLoyaltyVoucher;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Domain.Services;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class LoyaltyVoucherCoverageTests
{
    [Fact]
    public async Task ValidateLoyaltyVoucherQueryHandler_ShouldCoverAllValidationBranches()
    {
        var repo = new Mock<ILoyaltyRepository>();
        var handler = new ValidateLoyaltyVoucherQueryHandler(repo.Object);
        var userId = Guid.NewGuid();
        var walletId = Guid.NewGuid();

        (await handler.Handle(new ValidateLoyaltyVoucherQuery(Guid.Empty, "SP5K-1", 50000), CancellationToken.None))
            .Valid.Should().BeFalse();
        (await handler.Handle(new ValidateLoyaltyVoucherQuery(userId, " ", 50000), CancellationToken.None))
            .Valid.Should().BeFalse();

        repo.Setup(r => r.GetVoucherByCodeAsync(userId, "MISSING", It.IsAny<CancellationToken>()))
            .ReturnsAsync((LoyaltyVoucher?)null);
        (await handler.Handle(new ValidateLoyaltyVoucherQuery(userId, "MISSING", 50000), CancellationToken.None))
            .Valid.Should().BeFalse();

        var usedVoucher = LoyaltyVoucher.Create(walletId, userId, "USED-1", "5k", "desc", 5000m, 15000m, 50);
        usedVoucher.MarkAsUsed("BK-1");
        repo.Setup(r => r.GetVoucherByCodeAsync(userId, "USED-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(usedVoucher);
        (await handler.Handle(new ValidateLoyaltyVoucherQuery(userId, "USED-1", 50000), CancellationToken.None))
            .Message.Should().Contain("đã được sử dụng");

        var expiredVoucher = LoyaltyVoucher.Create(
            walletId, userId, "EXP-1", "5k", "desc", 5000m, 15000m, 50, validityDays: 1, utcNow: DateTime.UtcNow.AddDays(-5));
        repo.Setup(r => r.GetVoucherByCodeAsync(userId, "EXP-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(expiredVoucher);
        (await handler.Handle(new ValidateLoyaltyVoucherQuery(userId, "EXP-1", 50000), CancellationToken.None))
            .Message.Should().Contain("hết hạn");

        var validVoucher = LoyaltyVoucher.Create(walletId, userId, "OK-1", "10k", "desc", 10000m, 30000m, 100);
        repo.Setup(r => r.GetVoucherByCodeAsync(userId, "OK-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(validVoucher);

        (await handler.Handle(new ValidateLoyaltyVoucherQuery(userId, "OK-1", 20000), CancellationToken.None))
            .Message.Should().Contain("30");

        var ok = await handler.Handle(new ValidateLoyaltyVoucherQuery(userId, "OK-1", 50000), CancellationToken.None);
        ok.Valid.Should().BeTrue();
        ok.DiscountAmount.Should().Be(10000);
    }

    [Fact]
    public async Task GetLoyaltyVouchersQueryHandler_ShouldMapVouchersToDtos()
    {
        var userId = Guid.NewGuid();
        var voucher = LoyaltyVoucher.Create(Guid.NewGuid(), userId, "SP5K-ABC", "Voucher 5k", "Desc", 5000m, 15000m, 50);
        var repo = new Mock<ILoyaltyRepository>();
        repo.Setup(r => r.GetVouchersByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { voucher });

        var handler = new GetLoyaltyVouchersQueryHandler(repo.Object);
        var list = await handler.Handle(new GetLoyaltyVouchersQuery(userId), CancellationToken.None);

        list.Should().ContainSingle(v => v.Code == "SP5K-ABC" && v.DiscountAmount == 5000m);
    }

    [Fact]
    public async Task RedeemLoyaltyVoucherCommand_ShouldCoverValidatorAndHandlerErrorBranches()
    {
        var validator = new RedeemLoyaltyVoucherCommandValidator();
        validator.Validate(new RedeemLoyaltyVoucherCommand(Guid.NewGuid(), TierKey: "VOUCHER_10K")).IsValid.Should().BeTrue();
        validator.Validate(new RedeemLoyaltyVoucherCommand(Guid.NewGuid(), VoucherAmount: 9999m)).IsValid.Should().BeFalse();

        var walletRepo = new Mock<IWalletRepository>();
        var loyaltyRepo = new Mock<ILoyaltyRepository>();
        var uow = new Mock<IUnitOfWork>();
        var handler = new RedeemLoyaltyVoucherCommandHandler(walletRepo.Object, loyaltyRepo.Object, uow.Object);
        var userId = Guid.NewGuid();

        await FluentActions.Awaiting(() => handler.Handle(new RedeemLoyaltyVoucherCommand(userId, VoucherAmount: 9999m), CancellationToken.None))
            .Should().ThrowAsync<BadRequestException>();

        walletRepo.Setup(w => w.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync((Wallet?)null);
        await FluentActions.Awaiting(() => handler.Handle(new RedeemLoyaltyVoucherCommand(userId, VoucherAmount: 5000m), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();

        var lockedWallet = Wallet.Create(userId);
        lockedWallet.Lock();
        walletRepo.Setup(w => w.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(lockedWallet);
        await FluentActions.Awaiting(() => handler.Handle(new RedeemLoyaltyVoucherCommand(userId, VoucherAmount: 5000m), CancellationToken.None))
            .Should().ThrowAsync<BadRequestException>();

        var lowPointsWallet = Wallet.Create(userId);
        walletRepo.Setup(w => w.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(lowPointsWallet);
        await FluentActions.Awaiting(() => handler.Handle(new RedeemLoyaltyVoucherCommand(userId, VoucherAmount: 5000m), CancellationToken.None))
            .Should().ThrowAsync<BadRequestException>();

        // Colliding generated code falls back after 5 attempts
        var richWallet = Wallet.Create(userId);
        richWallet.EarnLoyaltyPoints(500);
        walletRepo.Setup(w => w.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(richWallet);
        var existingVoucher = LoyaltyVoucher.Create(richWallet.Id, userId, "SP5K-DUP", "5k", "desc", 5000m, 15000m, 50);
        loyaltyRepo.Setup(l => l.GetVoucherByCodeAsync(userId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingVoucher);

        var redeemed = await handler.Handle(new RedeemLoyaltyVoucherCommand(userId, VoucherAmount: 5000m), CancellationToken.None);
        redeemed.Voucher.Code.Should().StartWith("SP5K-");
    }

    [Fact]
    public void LoyaltyVoucher_LoyaltyPolicyCalculator_And_ReservationRefundResult_EdgeBranches()
    {
        var walletId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        Action badWallet = () => LoyaltyVoucher.Create(Guid.Empty, userId, "C1", "T", "D", 5000m, 15000m, 50);
        Action badUser = () => LoyaltyVoucher.Create(walletId, Guid.Empty, "C1", "T", "D", 5000m, 15000m, 50);
        Action badCode = () => LoyaltyVoucher.Create(walletId, userId, " ", "T", "D", 5000m, 15000m, 50);
        Action badDiscount = () => LoyaltyVoucher.Create(walletId, userId, "C1", "T", "D", 0m, 15000m, 50);
        Action badPoints = () => LoyaltyVoucher.Create(walletId, userId, "C1", "T", "D", 5000m, 15000m, 0);

        badWallet.Should().Throw<ArgumentException>();
        badUser.Should().Throw<ArgumentException>();
        badCode.Should().Throw<ArgumentException>();
        badDiscount.Should().Throw<ArgumentException>();
        badPoints.Should().Throw<ArgumentException>();

        var voucher = LoyaltyVoucher.Create(walletId, userId, "C1", "T", "D", 5000m, 15000m, 50, validityDays: 1, utcNow: DateTime.UtcNow.AddDays(-2));
        Action markExpired = () => voucher.MarkAsUsed("REF-1");
        markExpired.Should().Throw<InvalidOperationException>();
        // Calling MarkAsUsed again hits the Status == Expired branch directly
        markExpired.Should().Throw<InvalidOperationException>();
        voucher.GetEffectiveStatus(DateTime.UtcNow).Should().Be(LoyaltyVoucherStatus.Expired);

        var valid = LoyaltyVoucher.Create(walletId, userId, "C2", "T", "D", 5000m, 15000m, 50);
        valid.GetEffectiveStatus(DateTime.UtcNow).Should().Be(LoyaltyVoucherStatus.Available);
        valid.MarkAsUsed(" ", DateTime.UtcNow);
        valid.UsedReferenceId.Should().BeNull();
        Action secondUse = () => valid.MarkAsUsed("REF-2");
        secondUse.Should().Throw<InvalidOperationException>();
        valid.Status.Should().Be(LoyaltyVoucherStatus.Used);

        LoyaltyPolicyCalculator.ResolveVoucherPackage(null, "UNKNOWN").Should().BeNull();
        LoyaltyPolicyCalculator.ResolveVoucherPackage(null, null).Should().BeNull();
        LoyaltyPolicyCalculator.ResolveVoucherPackage(10000m, "UNKNOWN")!.TierKey.Should().Be("VOUCHER_10K");

        new ReservationRefundResult(30000m, 20000m, 10000m).RefundChannel.Should().Be("WalletAndCash");
        new ReservationRefundResult(10000m, 0m, 10000m).RefundChannel.Should().Be("CashCounter");
    }
}
