using FluentAssertions;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;

namespace SmartParking.Payment.Tests.UnitTests.Domain;

public class PaymentTransactionTests
{
    [Fact]
    public void Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        // Arrange
        var txnRef = "261103120000_1234";
        var amount = 50000m;
        var orderInfo = "Fee for parking session";
        var orderRef = Guid.NewGuid().ToString();
        var userId = Guid.NewGuid();

        // Act
        var transaction = PaymentTransaction.Create(
            transactionReference: txnRef,
            amount: amount,
            orderInfo: orderInfo,
            paymentMethod: PaymentMethod.Vnpay,
            paymentType: PaymentType.SessionFee,
            orderReferenceId: orderRef,
            userId: userId);

        // Assert
        transaction.Id.Should().NotBeEmpty();
        transaction.TransactionReference.Should().Be(txnRef);
        transaction.Amount.Should().Be(amount);
        transaction.OrderInfo.Should().Be(orderInfo);
        transaction.PaymentMethod.Should().Be(PaymentMethod.Vnpay);
        transaction.PaymentType.Should().Be(PaymentType.SessionFee);
        transaction.Status.Should().Be(PaymentStatus.Pending);
        transaction.OrderReferenceId.Should().Be(orderRef);
        transaction.UserId.Should().Be(userId);
        transaction.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
        transaction.UpdatedAt.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_WithEmptyTransactionReference_ShouldThrowArgumentException(string? invalidRef)
    {
        // Act
        var act = () => PaymentTransaction.Create(invalidRef!, 10000m, "Test");

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithMessage("*Transaction reference cannot be empty.*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1000)]
    public void Create_WithZeroOrNegativeAmount_ShouldThrowArgumentException(decimal invalidAmount)
    {
        // Act
        var act = () => PaymentTransaction.Create("TXN_123", invalidAmount, "Test");

        // Assert
        act.Should().Throw<ArgumentException>()
            .WithMessage("*Payment amount must be greater than zero.*");
    }

    [Fact]
    public void SetProcessing_WhenPending_ShouldUpdateStatus()
    {
        // Arrange
        var transaction = PaymentTransaction.Create("TXN_123", 25000m, "Test");

        // Act
        transaction.SetProcessing();

        // Assert
        transaction.Status.Should().Be(PaymentStatus.Processing);
        transaction.UpdatedAt.Should().NotBeNull();
    }

    [Fact]
    public void MarkAsCompleted_ShouldSetCompletedDetails()
    {
        // Arrange
        var transaction = PaymentTransaction.Create("TXN_123", 25000m, "Test");
        var payDate = DateTime.UtcNow;

        // Act
        transaction.MarkAsCompleted(
            vnpayTransactionNo: "14567890",
            bankCode: "NCB",
            bankTranNo: "VNP123456",
            cardType: "ATM",
            responseCode: "00",
            payDate: payDate);

        // Assert
        transaction.Status.Should().Be(PaymentStatus.Completed);
        transaction.VnpayTransactionNo.Should().Be("14567890");
        transaction.BankCode.Should().Be("NCB");
        transaction.BankTranNo.Should().Be("VNP123456");
        transaction.CardType.Should().Be("ATM");
        transaction.VnpayResponseCode.Should().Be("00");
        transaction.PayDate.Should().Be(payDate);
        transaction.UpdatedAt.Should().NotBeNull();
    }

    [Fact]
    public void MarkAsFailed_ShouldSetFailedDetails()
    {
        // Arrange
        var transaction = PaymentTransaction.Create("TXN_123", 25000m, "Test");

        // Act
        transaction.MarkAsFailed("Customer cancelled transaction", "24");

        // Assert
        transaction.Status.Should().Be(PaymentStatus.Failed);
        transaction.FailureReason.Should().Be("Customer cancelled transaction");
        transaction.VnpayResponseCode.Should().Be("24");
        transaction.UpdatedAt.Should().NotBeNull();
    }

    [Fact]
    public void MarkAsCancelled_ShouldSetCancelledStatus()
    {
        // Arrange
        var transaction = PaymentTransaction.Create("TXN_123", 25000m, "Test");

        // Act
        transaction.MarkAsCancelled("Expired timeout");

        // Assert
        transaction.Status.Should().Be(PaymentStatus.Cancelled);
        transaction.FailureReason.Should().Be("Expired timeout");
        transaction.UpdatedAt.Should().NotBeNull();
    }
}

