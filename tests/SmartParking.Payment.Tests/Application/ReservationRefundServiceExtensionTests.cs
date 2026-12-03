using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.Application;

/// <summary>
/// Unit tests verifying that completed <see cref="PaymentType.BookingExtension"/> transactions are settled
/// together with booking deposits when a reservation is closed without service.
/// </summary>
public class ReservationRefundServiceExtensionTests
{
    private readonly Mock<IPaymentRepository> _payments = new();
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<IBookingServiceGateway> _bookings = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    public ReservationRefundServiceExtensionTests()
    {
        _payments
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(
                It.IsAny<string>(),
                PaymentType.MonthlySubscription,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());

        _payments
            .Setup(p => p.GetPendingByOrderReferenceIdAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());

        _unitOfWork
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
    }

    [Fact]
    public async Task SettleWithDetailsAsync_CancelledReservationWithPaidWalletExtension_RefundsBothWithCancelPercent()
    {
        var userId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var extensionId = Guid.NewGuid();
        var cancelledAt = new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc);

        var deposit = CreateCompletedPayment(
            "DEP-001",
            40_000m,
            PaymentMethod.Wallet,
            PaymentType.BookingDeposit,
            reservationId.ToString(),
            userId,
            cancelledAt.AddHours(-2));
        var extensionPayment = CreateCompletedPayment(
            "EXT-001",
            10_000m,
            PaymentMethod.Wallet,
            PaymentType.BookingExtension,
            extensionId.ToString(),
            userId,
            cancelledAt.AddMinutes(-30));

        var wallet = Wallet.Create(userId, 0m);
        var walletTransactions = SetupWallet(wallet);

        _payments
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(
                reservationId.ToString(),
                PaymentType.BookingDeposit,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([deposit]);
        _payments
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(
                extensionId.ToString(),
                PaymentType.BookingExtension,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([extensionPayment]);
        _bookings
            .Setup(b => b.GetBookingDetailsAsync(reservationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateBookingDetails(
                reservationId,
                userId,
                "Cancelled",
                cancelledAt,
                refundPercent: 80,
                extensionIds: [extensionId]));

        var service = CreateService();

        var result = await service.SettleWithDetailsAsync(reservationId, percent: 80, reason: "Customer cancelled");

        result.TotalRefunded.Should().Be(40_000m);
        result.WalletRefunded.Should().Be(40_000m);
        result.CashRefundQueued.Should().Be(0m);
        wallet.Balance.Should().Be(40_000m);
        walletTransactions.Should().HaveCount(2);
        walletTransactions.Should().Contain(t => t.ReferenceId == "DEP-001" && t.Amount == 32_000m);
        walletTransactions.Should().Contain(t => t.ReferenceId == "EXT-001" && t.Amount == 8_000m);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SettleWithDetailsAsync_ExtensionPaidAfterCancel_RefundsExtensionInFull()
    {
        var userId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var extensionId = Guid.NewGuid();
        var cancelledAt = new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc);

        var deposit = CreateCompletedPayment(
            "DEP-002",
            40_000m,
            PaymentMethod.Wallet,
            PaymentType.BookingDeposit,
            reservationId.ToString(),
            userId,
            cancelledAt.AddHours(-1));
        var lateExtensionPayment = CreateCompletedPayment(
            "EXT-002",
            10_000m,
            PaymentMethod.Wallet,
            PaymentType.BookingExtension,
            extensionId.ToString(),
            userId,
            cancelledAt.AddMinutes(5));

        var wallet = Wallet.Create(userId, 0m);
        var walletTransactions = SetupWallet(wallet);

        _payments
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(
                reservationId.ToString(),
                PaymentType.BookingDeposit,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([deposit]);
        _payments
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(
                extensionId.ToString(),
                PaymentType.BookingExtension,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([lateExtensionPayment]);
        _bookings
            .Setup(b => b.GetBookingDetailsAsync(reservationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateBookingDetails(
                reservationId,
                userId,
                "Cancelled",
                cancelledAt,
                refundPercent: 50,
                extensionIds: [extensionId]));

        var service = CreateService();

        var result = await service.SettleWithDetailsAsync(reservationId, percent: 50, reason: "Late extension after cancel");

        result.TotalRefunded.Should().Be(30_000m);
        result.WalletRefunded.Should().Be(30_000m);
        result.CashRefundQueued.Should().Be(0m);
        wallet.Balance.Should().Be(30_000m);
        walletTransactions.Should().HaveCount(2);
        walletTransactions.Should().Contain(t => t.ReferenceId == "DEP-002" && t.Amount == 20_000m);
        walletTransactions.Should().Contain(t => t.ReferenceId == "EXT-002" && t.Amount == 10_000m);
    }

    [Fact]
    public async Task SettleWithDetailsAsync_HoldsDeposit_DoesNotTouchExtensionPayments()
    {
        var userId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var extensionId = Guid.NewGuid();

        var deposit = CreateCompletedPayment(
            "DEP-003",
            40_000m,
            PaymentMethod.Wallet,
            PaymentType.BookingDeposit,
            reservationId.ToString(),
            userId,
            DateTime.UtcNow.AddHours(-1));

        var wallet = Wallet.Create(userId, 0m);
        SetupWallet(wallet);

        _payments
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(
                reservationId.ToString(),
                PaymentType.BookingDeposit,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([deposit]);
        _bookings
            .Setup(b => b.GetBookingDetailsAsync(reservationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateBookingDetails(
                reservationId,
                userId,
                "Confirmed",
                cancelledAt: null,
                refundPercent: null,
                extensionIds: [extensionId]));

        var service = CreateService();

        var result = await service.SettleWithDetailsAsync(reservationId, percent: 100, reason: "Check confirmed");

        result.TotalRefunded.Should().Be(0m);
        wallet.Balance.Should().Be(0m);
        _payments.Verify(
            p => p.GetCompletedByOrderReferenceIdAsync(
                It.IsAny<string>(),
                PaymentType.BookingExtension,
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private ReservationRefundService CreateService() =>
        new(
            _payments.Object,
            _wallets.Object,
            _bookings.Object,
            _unitOfWork.Object,
            NullLogger<ReservationRefundService>.Instance);

    private List<WalletTransaction> SetupWallet(Wallet wallet)
    {
        var transactions = new List<WalletTransaction>();
        _wallets
            .Setup(w => w.GetByUserIdAsync(wallet.UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _wallets
            .Setup(w => w.HasRefundForReferenceAsync(wallet.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, string referenceId, CancellationToken _) =>
                transactions.Any(t => t.ReferenceId == referenceId));
        _wallets
            .Setup(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<WalletTransaction, CancellationToken>((tx, _) => transactions.Add(tx))
            .Returns(Task.CompletedTask);
        return transactions;
    }

    private static PaymentTransaction CreateCompletedPayment(
        string reference,
        decimal amount,
        PaymentMethod method,
        PaymentType type,
        string orderReferenceId,
        Guid userId,
        DateTime payDateUtc)
    {
        var tx = PaymentTransaction.Create(
            reference,
            amount,
            $"Payment {reference}",
            method,
            type,
            orderReferenceId,
            userId);
        tx.MarkAsCompleted(null, null, null, null, "00", payDateUtc);
        return tx;
    }

    private static BookingDetails CreateBookingDetails(
        Guid reservationId,
        Guid userId,
        string status,
        DateTime? cancelledAt,
        int? refundPercent,
        IReadOnlyList<Guid>? extensionIds) =>
        new(
            Id: reservationId,
            Code: "RES-TEST",
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "A-01",
            PlateNumber: "51A-12345",
            Status: status,
            TotalAmount: 50_000m,
            IsHoldExpired: false,
            HoldExpiresAt: (cancelledAt ?? DateTime.UtcNow).AddHours(1),
            CancelledAt: cancelledAt,
            CancellationRefundPercent: refundPercent,
            ExtensionIds: extensionIds);

    [Fact]
    public async Task SettleWithDetailsAsync_NoDepositButPaidExtension_StillRefundsExtension()
    {
        var userId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var extensionId = Guid.NewGuid();
        var cancelledAt = new DateTime(2026, 12, 10, 6, 0, 0, DateTimeKind.Utc);
        var extensionPayment = CreateCompletedPayment(
            "EXT-0VND", 10_000m, PaymentMethod.Wallet, PaymentType.BookingExtension,
            extensionId.ToString(), userId, cancelledAt.AddMinutes(-30));
        var wallet = Wallet.Create(userId, 0m);
        SetupWallet(wallet);

        _payments
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(reservationId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());
        _payments
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(extensionId.ToString(), PaymentType.BookingExtension, It.IsAny<CancellationToken>()))
            .ReturnsAsync([extensionPayment]);
        _bookings
            .Setup(b => b.GetBookingDetailsAsync(reservationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateBookingDetails(reservationId, userId, "Cancelled", cancelledAt, refundPercent: 100, extensionIds: [extensionId]));

        var result = await CreateService().SettleWithDetailsAsync(reservationId, percent: 100, reason: "Customer cancelled");

        result.TotalRefunded.Should().Be(10_000m);
        _bookings.Verify(b => b.GetBookingDetailsAsync(reservationId, It.IsAny<CancellationToken>()), Times.Once);
    }

}
