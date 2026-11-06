using FluentAssertions;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Tests.UnitTests.Domain;

public class WalletTests
{
    [Fact]
    public void Create_WithValidUserId_ShouldInitializeWithZeroBalance()
    {
        // Arrange
        var userId = Guid.NewGuid();

        // Act
        var wallet = Wallet.Create(userId);

        // Assert
        wallet.Id.Should().NotBeEmpty();
        wallet.UserId.Should().Be(userId);
        wallet.Balance.Should().Be(0m);
        wallet.Currency.Should().Be("VND");
        wallet.Status.Should().Be(WalletStatus.Active);
        wallet.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Deposit_WithPositiveAmount_ShouldIncreaseBalance()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());

        // Act
        wallet.Deposit(100000m);

        // Assert
        wallet.Balance.Should().Be(100000m);
        wallet.UpdatedAt.Should().NotBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50000)]
    public void Deposit_WithZeroOrNegativeAmount_ShouldThrowArgumentException(decimal amount)
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());

        // Act
        var act = () => wallet.Deposit(amount);

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithMessage("*Số tiền nạp vào ví phải lớn hơn 0.*");
    }

    [Fact]
    public void Deposit_WhenWalletIsLocked_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Lock("Bị khóa do vi phạm");

        // Act
        var act = () => wallet.Deposit(50000m);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Ví đang bị khóa*");
    }

    [Fact]
    public void Withdraw_WithValidAmount_ShouldDecreaseBalance()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Deposit(200000m);

        // Act
        wallet.Withdraw(50000m);

        // Assert
        wallet.Balance.Should().Be(150000m);
    }

    [Fact]
    public void Withdraw_WithAmountExceedingBalance_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Deposit(30000m);

        // Act
        var act = () => wallet.Withdraw(50000m);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Số dư trong ví không đủ*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10000)]
    public void Withdraw_WithZeroOrNegativeAmount_ShouldThrowArgumentException(decimal amount)
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Deposit(100000m);

        // Act
        var act = () => wallet.Withdraw(amount);

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithMessage("*Số tiền rút phải lớn hơn 0.*");
    }

    [Fact]
    public void Deduct_WithValidAmount_ShouldDecreaseBalance()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Deposit(100000m);

        // Act
        wallet.Deduct(40000m);

        // Assert
        wallet.Balance.Should().Be(60000m);
    }

    [Fact]
    public void Deduct_WithAmountExceedingBalance_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Deposit(20000m);

        // Act
        var act = () => wallet.Deduct(50000m);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Số dư ví không đủ*");
    }

    [Fact]
    public void Refund_WithPositiveAmount_ShouldIncreaseBalance()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Deposit(50000m);

        // Act
        wallet.Refund(25000m);

        // Assert
        wallet.Balance.Should().Be(75000m);
    }

    [Fact]
    public void Lock_WhenActive_ShouldChangeStatusToLocked()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());

        // Act
        wallet.Lock("Admin lock");

        // Assert
        wallet.Status.Should().Be(WalletStatus.Locked);
    }

    [Fact]
    public void Unlock_WhenLocked_ShouldChangeStatusToActive()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Lock("Admin lock");

        // Act
        wallet.Unlock();

        // Assert
        wallet.Status.Should().Be(WalletStatus.Active);
    }

    [Fact]
    public void SetPin_WhenWalletHasNoPin_ShouldSetPinHashSuccessfully()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        var pinHash = "$2a$11$hashedPinString";

        // Act
        wallet.SetPin(pinHash);

        // Assert
        wallet.HasPin.Should().BeTrue();
        wallet.PinHash.Should().Be(pinHash);
        wallet.FailedPinAttempts.Should().Be(0);
    }

    [Fact]
    public void SetPin_WhenWalletAlreadyHasPin_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.SetPin("$2a$11$oldPinHash");

        // Act
        var act = () => wallet.SetPin("$2a$11$newPinHash");

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Ví đã có mã PIN*");
    }

    [Fact]
    public void ChangePin_WithValidNewPinHash_ShouldUpdatePinHashAndResetAttempts()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.SetPin("$2a$11$oldPinHash");
        wallet.RecordFailedPinAttempt();

        // Act
        wallet.ChangePin("$2a$11$newPinHash");

        // Assert
        wallet.PinHash.Should().Be("$2a$11$newPinHash");
        wallet.FailedPinAttempts.Should().Be(0);
    }

    [Fact]
    public void RecordFailedPinAttempt_WhenCalledLessThan5Times_ShouldIncrementCounter()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.SetPin("$2a$11$pinHash");

        // Act
        wallet.RecordFailedPinAttempt();
        wallet.RecordFailedPinAttempt();

        // Assert
        wallet.FailedPinAttempts.Should().Be(2);
        wallet.Status.Should().Be(WalletStatus.Active);
    }

    [Fact]
    public void RecordFailedPinAttempt_WhenCalled5Times_ShouldLockWalletAutomatically()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.SetPin("$2a$11$pinHash");

        // Act
        for (int i = 0; i < 5; i++)
        {
            wallet.RecordFailedPinAttempt();
        }

        // Assert
        wallet.FailedPinAttempts.Should().Be(5);
        wallet.Status.Should().Be(WalletStatus.Locked);
    }

    [Fact]
    public void ResetFailedPinAttempts_ShouldSetCounterToZero()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.SetPin("$2a$11$pinHash");
        wallet.RecordFailedPinAttempt();

        // Act
        wallet.ResetFailedPinAttempts();

        // Assert
        wallet.FailedPinAttempts.Should().Be(0);
    }

    [Fact]
    public void UpdateSettings_WithValidLimits_ShouldUpdateThresholds()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());

        // Act
        wallet.UpdateSettings(100000m, 2000000m, 10000000m);

        // Assert
        wallet.LowBalanceAlertThreshold.Should().Be(100000m);
        wallet.PinFreePaymentLimit.Should().Be(2000000m);
        wallet.DailySpendingLimit.Should().Be(10000000m);
        wallet.UpdatedAt.Should().NotBeNull();
    }

    [Theory]
    [InlineData(-1000, 1000000, 5000000)]
    [InlineData(50000, -1000, 5000000)]
    [InlineData(50000, 1000000, -1000)]
    public void UpdateSettings_WithNegativeValue_ShouldThrowArgumentException(
        decimal lowBalance, decimal pinFree, decimal daily)
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());

        // Act
        var act = () => wallet.UpdateSettings(lowBalance, pinFree, daily);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ToggleLock_WhenActive_ShouldLockWallet()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());

        // Act
        wallet.ToggleLock("Tạm khóa theo yêu cầu");

        // Assert
        wallet.Status.Should().Be(WalletStatus.Locked);
    }

    [Fact]
    public void ToggleLock_WhenLocked_ShouldUnlockWallet()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Lock("Tạm khóa");

        // Act
        wallet.ToggleLock();

        // Assert
        wallet.Status.Should().Be(WalletStatus.Active);
    }

    [Fact]
    public void IsLowBalance_WhenBalanceBelowThreshold_ShouldReturnTrue()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Deposit(30000m);
        wallet.UpdateSettings(50000m, 1000000m, 5000000m);

        // Assert
        wallet.IsLowBalance.Should().BeTrue();
    }

    [Fact]
    public void IsLowBalance_WhenBalanceEqualOrAboveThreshold_ShouldReturnFalse()
    {
        // Arrange
        var wallet = Wallet.Create(Guid.NewGuid());
        wallet.Deposit(50000m);
        wallet.UpdateSettings(50000m, 1000000m, 5000000m);

        // Assert
        wallet.IsLowBalance.Should().BeFalse();
    }
}
