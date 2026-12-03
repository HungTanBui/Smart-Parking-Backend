using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class MonthlySubscriptionRefundTests
{
    private static PaymentTransaction CompletedOrderPayment(
        Guid orderId,
        Guid userId,
        PaymentMethod method,
        PaymentType paymentType,
        decimal amount = 1_500_000m,
        DateTime? paidAt = null)
    {
        var tx = PaymentTransaction.Create(
            "SUBPAY_" + Guid.NewGuid().ToString("N")[..8],
            amount,
            "Thanh toán vé tháng",
            method,
            paymentType,
            orderId.ToString(),
            userId,
            Guid.NewGuid());
        tx.MarkAsCompleted("GW-1", "NCB", "BT-1", "ATM", "00", paidAt ?? DateTime.UtcNow.AddMinutes(-5));
        return tx;
    }

    private static BookingDetails BookingInfo(
        Guid orderId,
        Guid userId,
        string status,
        decimal amount = 1_500_000m,
        DateTime? cancelledAt = null,
        int? refundPercent = null) =>
        new(
            orderId,
            "SUBORD-20261123-100001",
            userId,
            Guid.NewGuid(),
            Guid.Empty,
            string.Empty,
            "51A-12345",
            status,
            amount,
            false,
            DateTime.UtcNow.AddMinutes(10),
            cancelledAt,
            refundPercent);

    [Fact]
    public async Task SettleWithDetailsAsync_WhenSubscriptionPaidViaVnpayMonthlySubscription_ShouldRefundWalletInFull()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        var payment = CompletedOrderPayment(orderId, userId, PaymentMethod.Vnpay, PaymentType.MonthlySubscription);

        var paymentRepo = new Mock<IPaymentRepository>();
        paymentRepo.Setup(r => r.GetCompletedByOrderReferenceIdAsync(orderId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());
        paymentRepo.Setup(r => r.GetCompletedByOrderReferenceIdAsync(orderId.ToString(), PaymentType.MonthlySubscription, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { payment });

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        var bookings = new Mock<IBookingServiceGateway>();
        bookings.Setup(b => b.GetBookingDetailsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BookingInfo(orderId, userId, "Cancelled", cancelledAt: DateTime.UtcNow, refundPercent: 100));

        var uow = new Mock<IUnitOfWork>();
        var sut = new ReservationRefundService(
            paymentRepo.Object,
            walletRepo.Object,
            bookings.Object,
            uow.Object,
            NullLogger<ReservationRefundService>.Instance);

        var result = await sut.SettleWithDetailsAsync(orderId, 100, "vé tháng SUB-1 đã bị huỷ");

        result.TotalRefunded.Should().Be(1_500_000m);
        result.WalletRefunded.Should().Be(1_500_000m);
        result.CashRefundQueued.Should().Be(0m);
        result.RefundChannel.Should().Be("Wallet");
        wallet.Balance.Should().Be(1_500_000m);
        walletRepo.Verify(w => w.AddTransactionAsync(
            It.Is<WalletTransaction>(t => t.Description.Contains("Hoàn tiền vé tháng")),
            It.IsAny<CancellationToken>()), Times.Once);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SettleWithDetailsAsync_WhenSubscriptionCancelledInsideLastHour_ShouldRefundZeroAndNotOverrideOnRetry()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var cancelledAt = DateTime.UtcNow.AddMinutes(-1);
        var wallet = Wallet.Create(userId);
        var payment = CompletedOrderPayment(
            orderId,
            userId,
            PaymentMethod.PayOs,
            PaymentType.MonthlySubscription,
            paidAt: cancelledAt.AddMinutes(-5));

        var paymentRepo = new Mock<IPaymentRepository>();
        paymentRepo.Setup(r => r.GetCompletedByOrderReferenceIdAsync(orderId.ToString(), PaymentType.MonthlySubscription, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { payment });

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        var bookings = new Mock<IBookingServiceGateway>();
        bookings.Setup(b => b.GetBookingDetailsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BookingInfo(orderId, userId, "Cancelled", cancelledAt: cancelledAt, refundPercent: 0));

        var uow = new Mock<IUnitOfWork>();
        var sut = new ReservationRefundService(
            paymentRepo.Object,
            walletRepo.Object,
            bookings.Object,
            uow.Object,
            NullLogger<ReservationRefundService>.Instance);

        // Even if a retry passes percent=100, stored CancellationRefundPercent=0 must win for payments made before cancellation.
        var result = await sut.SettleWithDetailsAsync(orderId, 100, "vé tháng SUB-1 đã bị huỷ");

        result.TotalRefunded.Should().Be(0m);
        result.RefundChannel.Should().Be("None");
        wallet.Balance.Should().Be(0m);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SettleWithDetailsAsync_WhenSubscriptionPaidByCashForUser_ShouldRefundToWallet()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        var payment = CompletedOrderPayment(orderId, userId, PaymentMethod.Cash, PaymentType.MonthlySubscription);

        var paymentRepo = new Mock<IPaymentRepository>();
        paymentRepo.Setup(r => r.GetCompletedByOrderReferenceIdAsync(orderId.ToString(), PaymentType.MonthlySubscription, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { payment });

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        var bookings = new Mock<IBookingServiceGateway>();
        bookings.Setup(b => b.GetBookingDetailsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BookingInfo(orderId, userId, "Cancelled", cancelledAt: DateTime.UtcNow, refundPercent: 100));

        var uow = new Mock<IUnitOfWork>();
        var sut = new ReservationRefundService(
            paymentRepo.Object,
            walletRepo.Object,
            bookings.Object,
            uow.Object,
            NullLogger<ReservationRefundService>.Instance);

        var result = await sut.SettleWithDetailsAsync(orderId, 100, "vé tháng SUB-1 đã bị huỷ");

        result.TotalRefunded.Should().Be(1_500_000m);
        result.WalletRefunded.Should().Be(1_500_000m);
        result.CashRefundQueued.Should().Be(0m);
        result.RefundChannel.Should().Be("Wallet");
        wallet.Balance.Should().Be(1_500_000m);
        walletRepo.Verify(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
        paymentRepo.Verify(p => p.AddAsync(
            It.Is<PaymentTransaction>(t => t.PaymentType == PaymentType.CashRefund),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SettleWithDetailsAsync_WhenSubscriptionPaidByWalletBookingDeposit_ShouldRefundWalletInFull()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        var payment = CompletedOrderPayment(orderId, userId, PaymentMethod.Wallet, PaymentType.BookingDeposit);

        var paymentRepo = new Mock<IPaymentRepository>();
        paymentRepo.Setup(r => r.GetCompletedByOrderReferenceIdAsync(orderId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { payment });

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        var bookings = new Mock<IBookingServiceGateway>();
        bookings.Setup(b => b.GetBookingDetailsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BookingInfo(orderId, userId, "Cancelled", cancelledAt: DateTime.UtcNow, refundPercent: 100));

        var sut = new ReservationRefundService(
            paymentRepo.Object,
            walletRepo.Object,
            bookings.Object,
            new Mock<IUnitOfWork>().Object,
            NullLogger<ReservationRefundService>.Instance);

        var result = await sut.SettleWithDetailsAsync(orderId, 100, "vé tháng SUB-1 đã bị huỷ");

        result.TotalRefunded.Should().Be(1_500_000m);
        result.RefundChannel.Should().Be("Wallet");
        wallet.Balance.Should().Be(1_500_000m);
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("Expired")]
    public async Task CompleteAsync_WhenLateMonthlySubscriptionCompletesForClosedOrder_ShouldAutoRefundWalletAndSkipEvent(string status)
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        var bookings = new Mock<IBookingServiceGateway>();
        bookings.Setup(b => b.GetBookingDetailsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BookingInfo(orderId, userId, status));

        var publisher = new Mock<IPaymentEventPublisher>();
        var sut = new PaymentCompletionService(
            new Mock<IPaymentRepository>().Object,
            walletRepo.Object,
            new Mock<IUnitOfWork>().Object,
            new Mock<ISender>().Object,
            NullLogger<PaymentCompletionService>.Instance,
            publisher.Object,
            bookings.Object);

        var tx = PaymentTransaction.Create(
            "REF_LATE_SUB",
            1_500_000m,
            "Thanh toán vé tháng",
            PaymentMethod.PayOs,
            PaymentType.MonthlySubscription,
            orderId.ToString(),
            userId);
        var details = new PaymentCompletionDetails("GW", "MB", "BT", "QR", "00", DateTime.UtcNow, "Nguyen Van A");

        await sut.CompleteAsync(tx, details, CancellationToken.None);

        wallet.Balance.Should().Be(1_500_000m);
        publisher.Verify(p => p.PublishPaymentSucceededAsync(It.IsAny<PaymentSucceededEvent>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PaymentLinkGuard_WhenMonthlySubscriptionPendingAndUnpaid_ShouldAllow_AndBlockAfterWalletPay()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var bookings = new Mock<IBookingServiceGateway>();
        bookings.Setup(b => b.GetBookingDetailsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BookingInfo(orderId, userId, "Pending", amount: 1_500_000m));

        var paymentRepo = new Mock<IPaymentRepository>();
        var walletRepo = new Mock<IWalletRepository>();

        await PaymentLinkGuard.EnsurePayableAsync(
            walletRepo.Object,
            bookings.Object,
            paymentRepo.Object,
            PaymentType.MonthlySubscription,
            orderId.ToString(),
            userId,
            1_500_000m,
            CancellationToken.None);

        paymentRepo.Setup(r => r.GetCompletedByOrderReferenceIdAsync(orderId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { CompletedOrderPayment(orderId, userId, PaymentMethod.Wallet, PaymentType.BookingDeposit) });

        var act = () => PaymentLinkGuard.EnsurePayableAsync(
            walletRepo.Object,
            bookings.Object,
            paymentRepo.Object,
            PaymentType.MonthlySubscription,
            orderId.ToString(),
            userId,
            1_500_000m,
            CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>();
    }

    /// <summary>Checks that a paid monthly order cannot be charged again.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WhenOrderAlreadyPaidViaMonthlySubscription_ShouldRejectWithoutCharging()
    {
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(3_000_000m);

        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        var bookings = new Mock<IBookingServiceGateway>();
        bookings.Setup(b => b.GetBookingDetailsAsync(orderId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BookingInfo(orderId, userId, "Pending", amount: 1_500_000m));

        var paymentRepo = new Mock<IPaymentRepository>();
        paymentRepo.Setup(r => r.GetCompletedByOrderReferenceIdAsync(orderId.ToString(), PaymentType.MonthlySubscription, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { CompletedOrderPayment(orderId, userId, PaymentMethod.Vnpay, PaymentType.MonthlySubscription) });

        var handler = new PayBookingWithWalletCommandHandler(
            walletRepo.Object,
            paymentRepo.Object,
            bookings.Object,
            new Mock<IUnitOfWork>().Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance, Mock.Of<IPinHasher>());

        var act = () => handler.Handle(new PayBookingWithWalletCommand(userId, orderId), CancellationToken.None);

        await act.Should().ThrowAsync<ConflictException>();
        wallet.Balance.Should().Be(3_000_000m);
    }
}
