using FluentAssertions;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Tests.UnitTests.Domain;

public class WalletEdgeCaseTests
{
    /// <summary>Checks missing PINs and nonpositive reward grants cannot mutate wallet security or rewards.</summary>
    [Fact]
    public void ChangePinOrEarnPoints_InvalidStateOrAmount_RejectsMutation()
    {
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Invoking(w => w.ChangePin("hash")).Should().Throw<InvalidOperationException>();
        wallet.SetPin("old");
        wallet.Invoking(w => w.ChangePin(" ")).Should().Throw<ArgumentException>().Which.ParamName.Should().Be("newPinHash");
        wallet.Invoking(w => w.EarnLoyaltyPoints(0)).Should().Throw<ArgumentException>().Which.ParamName.Should().Be("points");
        wallet.PinHash.Should().Be("old"); wallet.LoyaltyPoints.Should().Be(0); wallet.LifetimeLoyaltyPoints.Should().Be(0);
    }

    /// <summary>Checks invalid spending settings do not partially update the wallet.</summary>
    /// <param name="threshold">The low balance threshold.</param>
    /// <param name="pinLimit">The PIN-free limit.</param>
    /// <param name="dailyLimit">The daily limit.</param>
    /// <param name="field">The rejected field.</param>
    [Theory]
    [InlineData(-1, 0, 0, "lowBalanceAlertThreshold")]
    [InlineData(0, -1, 0, "pinFreePaymentLimit")]
    [InlineData(0, 0, -1, "dailySpendingLimit")]
    public void UpdateSettings_NegativeLimit_ThrowsWithoutChangingSettings(decimal threshold, decimal pinLimit, decimal dailyLimit, string field)
    {
        var wallet = Wallet.Create(Guid.NewGuid()); wallet.UpdateSettings(10, 20, 30);
        wallet.Invoking(w => w.UpdateSettings(threshold, pinLimit, dailyLimit)).Should().Throw<ArgumentException>().Which.ParamName.Should().Be(field);
        wallet.LowBalanceAlertThreshold.Should().Be(10); wallet.PinFreePaymentLimit.Should().Be(20); wallet.DailySpendingLimit.Should().Be(30);
    }

    /// <summary>Checks failed attempts lock at the configured boundary and a successful PIN change resets failures.</summary>
    [Fact]
    public void PinAttempts_AtLockBoundary_LocksAndUnlockRestoresPinChanges()
    {
        var wallet = Wallet.Create(Guid.NewGuid(), pinHash: "old");
        wallet.RecordFailedPinAttempt(2); wallet.Status.Should().Be(WalletStatus.Active);
        wallet.RecordFailedPinAttempt(2); wallet.Status.Should().Be(WalletStatus.Locked);
        wallet.Invoking(w => w.ChangePin("new")).Should().Throw<InvalidOperationException>();
        wallet.Invoking(w => w.SetPin("new")).Should().Throw<InvalidOperationException>();
        wallet.Unlock(); wallet.ChangePin("new");
        wallet.PinHash.Should().Be("new"); wallet.FailedPinAttempts.Should().Be(0);
        wallet.RecordFailedPinAttempt(); wallet.ResetFailedPinAttempts();
        var updated = wallet.UpdatedAt; wallet.ResetFailedPinAttempts();
        wallet.FailedPinAttempts.Should().Be(0); wallet.UpdatedAt.Should().Be(updated);
    }

    /// <summary>Checks redemption rejects invalid increments and insufficient points without deducting rewards.</summary>
    /// <param name="points">The redemption amount.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    [InlineData(101)]
    public void RedeemLoyaltyPoints_InvalidIncrement_LeavesBalanceUnchanged(int points)
    {
        var wallet = Wallet.Create(Guid.NewGuid()); wallet.EarnLoyaltyPoints(500);
        wallet.Invoking(w => w.RedeemLoyaltyPoints(points)).Should().Throw<ArgumentException>();
        wallet.LoyaltyPoints.Should().Be(500); wallet.LifetimeLoyaltyPoints.Should().Be(500);
    }

    /// <summary>Checks reward redemption preserves lifetime rewards and respects wallet locking.</summary>
    [Fact]
    public void RedeemLoyaltyPoints_LockedOrInsufficient_ThrowsAndPreservesPoints()
    {
        var wallet = Wallet.Create(Guid.NewGuid()); wallet.EarnLoyaltyPoints(500);
        wallet.Lock(); wallet.Invoking(w => w.RedeemLoyaltyPoints(100)).Should().Throw<InvalidOperationException>();
        wallet.Unlock(); wallet.Invoking(w => w.RedeemLoyaltyPoints(600)).Should().Throw<InvalidOperationException>();
        wallet.RedeemLoyaltyPoints(100);
        wallet.LoyaltyPoints.Should().Be(400); wallet.LifetimeLoyaltyPoints.Should().Be(500);
    }
}
