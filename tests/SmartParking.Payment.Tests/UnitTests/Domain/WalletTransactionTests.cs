using FluentAssertions;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Tests.UnitTests.Domain;

public class WalletTransactionTests
{
    [Fact]
    public void CreateAdjustment_WhenReducingBalance_CreatesCompletedAdjustmentRecord()
    {
        var walletId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        const string description = "Điều chỉnh số dư ví theo yêu cầu người dùng";

        var transaction = WalletTransaction.CreateAdjustment(
            walletId,
            userId,
            300000m,
            0m,
            description);

        transaction.WalletId.Should().Be(walletId);
        transaction.UserId.Should().Be(userId);
        transaction.TransactionType.Should().Be(WalletTransactionType.Adjustment);
        transaction.Amount.Should().Be(300000m);
        transaction.BalanceBefore.Should().Be(300000m);
        transaction.BalanceAfter.Should().Be(0m);
        transaction.Status.Should().Be(WalletTransactionStatus.Completed);
        transaction.Description.Should().Be(description);
        transaction.CompletedAt.Should().NotBeNull();
    }
}
