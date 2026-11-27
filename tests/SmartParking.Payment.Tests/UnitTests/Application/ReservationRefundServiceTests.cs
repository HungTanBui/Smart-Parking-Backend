using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class ReservationRefundServiceTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _bookingId = Guid.NewGuid();
    private readonly Wallet _wallet;
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<IPaymentRepository> _payments = new();
    private readonly Mock<IBookingServiceGateway> _bookings = new();
    private readonly HashSet<string> _refunded = new();

    public ReservationRefundServiceTests()
    {
        _wallet = Wallet.Create(_userId);
        _wallets.Setup(w => w.GetByUserIdAsync(_userId, It.IsAny<CancellationToken>())).ReturnsAsync(_wallet);
        _wallets.Setup(w => w.HasRefundForReferenceAsync(_wallet.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, string reference, CancellationToken _) => _refunded.Contains(reference));
        _wallets.Setup(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()))
            .Callback((WalletTransaction t, CancellationToken _) => _refunded.Add(t.ReferenceId!))
            .Returns(Task.CompletedTask);
    }

    private PaymentTransaction Deposit(string reference)
    {
        var tx = PaymentTransaction.Create(reference, 90000m, "deposit", PaymentMethod.Vnpay, PaymentType.BookingDeposit, _bookingId.ToString(), _userId);
        tx.MarkAsCompleted("1", "NCB", "1", "ATM", "00", DateTime.UtcNow);
        return tx;
    }

    private DateTime? _cancelledAt;
    private int? _cancelPercent;

    private ReservationRefundService Service(string bookingStatus, params PaymentTransaction[] deposits)
    {
        _payments.Setup(p => p.GetCompletedByOrderReferenceIdAsync(_bookingId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(deposits.ToList());
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK-1", _userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345", bookingStatus, 90000m, false, DateTime.UtcNow, _cancelledAt, _cancelPercent));
        return new ReservationRefundService(_payments.Object, _wallets.Object, _bookings.Object, Mock.Of<IUnitOfWork>(),
            NullLogger<ReservationRefundService>.Instance);
    }

    [Fact]
    public async Task SettleAsync_WhenBookingStillPending_ShouldRefundNothing()
    {
        // Arrange
        var service = Service("Pending", Deposit("A"));

        // Act
        var refunded = await service.SettleAsync(_bookingId, 100, "test");

        // Assert
        refunded.Should().Be(0m);
        _wallet.Balance.Should().Be(0m);
    }

    [Fact]
    public async Task SettleAsync_WhenConfirmedAndPaidTwice_ShouldRefundOnlyTheSecondDeposit()
    {
        // Arrange
        var service = Service("Confirmed", Deposit("A"), Deposit("B"));

        // Act
        var refunded = await service.SettleAsync(_bookingId, 100, "test");

        // Assert
        refunded.Should().Be(90000m);
        _refunded.Should().BeEquivalentTo(new[] { "B" });
    }

    [Fact]
    public async Task SettleAsync_WhenFirstDepositAlreadyRefunded_ShouldKeepTheSecond()
    {
        // Arrange
        _refunded.Add("A");
        var service = Service("Confirmed", Deposit("A"), Deposit("B"));

        // Act
        var refunded = await service.SettleAsync(_bookingId, 100, "test");

        // Assert
        refunded.Should().Be(0m, "the booking keeps the one deposit that was not refunded yet");
    }

    [Fact]
    public async Task SettleAsync_WhenCancelledTwice_ShouldRefundEachDepositOnce()
    {
        // Arrange
        var service = Service("Cancelled", Deposit("A"));

        // Act
        var first = await service.SettleAsync(_bookingId, 100, "test");
        var second = await service.SettleAsync(_bookingId, 100, "test");

        // Assert
        first.Should().Be(90000m);
        second.Should().Be(0m);
        _wallet.Balance.Should().Be(90000m);
    }

    [Fact]
    public async Task SettleAsync_WhenCancelledAtZeroPercent_ShouldKeepEarlierDepositAndRefundLaterOneInFull()
    {
        // Arrange: paid by one deposit, cancelled inside the last hour (0%), then a second link was paid afterwards
        var early = Deposit("A");
        _cancelledAt = DateTime.UtcNow.AddSeconds(1);
        _cancelPercent = 0;
        System.Threading.Thread.Sleep(1100);
        var late = Deposit("B");
        var service = Service("Cancelled", early, late);

        // Act: a later 100% request (consumer rejection) must not override the 0% decided at cancel time
        var refunded = await service.SettleAsync(_bookingId, 100, "test");

        // Assert
        refunded.Should().Be(90000m);
        _refunded.Should().BeEquivalentTo(new[] { "B" });
    }

    [Fact]
    public async Task SettleWithDetailsAsync_WhenGatewayPayerHasNoWallet_ShouldAutoCreateSingleWalletAndCreditAllDeposits()
    {
        // Arrange: user paid twice via VNPay without ever opening/creating a wallet first
        var first = Deposit("VNP_NO_WALLET_1");
        var second = Deposit("VNP_NO_WALLET_2");
        Wallet? addedWallet = null;
        var addedTransactions = new List<WalletTransaction>();
        var mockWallets = new Mock<IWalletRepository>();
        mockWallets.Setup(w => w.GetByUserIdAsync(_userId, It.IsAny<CancellationToken>())).ReturnsAsync((Wallet?)null);
        mockWallets.Setup(w => w.AddAsync(It.IsAny<Wallet>(), It.IsAny<CancellationToken>()))
            .Callback((Wallet w, CancellationToken _) => addedWallet = w)
            .Returns(Task.CompletedTask);
        mockWallets.Setup(w => w.HasRefundForReferenceAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        mockWallets.Setup(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()))
            .Callback((WalletTransaction t, CancellationToken _) => addedTransactions.Add(t))
            .Returns(Task.CompletedTask);

        _payments.Setup(p => p.GetCompletedByOrderReferenceIdAsync(_bookingId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { first, second });
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK-NEW-WALLET", _userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345", "Cancelled", 90000m, false, DateTime.UtcNow));

        var uow = new Mock<IUnitOfWork>();
        var service = new ReservationRefundService(_payments.Object, mockWallets.Object, _bookings.Object, uow.Object,
            NullLogger<ReservationRefundService>.Instance);

        // Act
        var result = await service.SettleWithDetailsAsync(_bookingId, 100, "cancel");

        // Assert
        result.TotalRefunded.Should().Be(180000m);
        result.WalletRefunded.Should().Be(180000m);
        result.CashRefundQueued.Should().Be(0m);
        result.RefundChannel.Should().Be("Wallet");
        addedWallet.Should().NotBeNull();
        addedWallet!.Balance.Should().Be(180000m);
        addedTransactions.Should().HaveCount(2);
        mockWallets.Verify(w => w.AddAsync(It.IsAny<Wallet>(), It.IsAny<CancellationToken>()), Times.Once);
        mockWallets.Verify(w => w.UpdateAsync(It.IsAny<Wallet>(), It.IsAny<CancellationToken>()), Times.Never);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SettleWithDetailsAsync_WhenNoDeposits_ShouldReturnNoneChannel()
    {
        // Arrange
        var service = Service("Cancelled");

        // Act
        var result = await service.SettleWithDetailsAsync(_bookingId, 100, "cancel");

        // Assert
        result.TotalRefunded.Should().Be(0m);
        result.RefundChannel.Should().Be("None");
    }

    /// <summary>
    /// Verifies that cancelling a booking with both wallet and anonymous cash deposits reports the WalletAndCash refund channel.
    /// </summary>
    [Fact]
    public async Task SettleWithDetailsAsync_WhenCancelledWithWalletAndCashDeposits_ShouldReturnWalletAndCashChannel()
    {
        var lotId = Guid.NewGuid();
        var walletDeposit = Deposit("VNP_MIX_1");
        var cashDeposit = PaymentTransaction.Create("CASH_MIX_1", 50000m, "cash deposit", PaymentMethod.Cash, PaymentType.BookingDeposit, _bookingId.ToString(), null, lotId);
        cashDeposit.MarkAsCompleted("C1", "CASH", "C1", "CASH", "00", DateTime.UtcNow);

        var service = Service("Cancelled", walletDeposit, cashDeposit);

        var result = await service.SettleWithDetailsAsync(_bookingId, 100, "cancel");

        result.WalletRefunded.Should().Be(90000m);
        result.CashRefundQueued.Should().Be(50000m);
        result.TotalRefunded.Should().Be(140000m);
        result.RefundChannel.Should().Be("WalletAndCash");
    }

    /// <summary>
    /// Verifies that cancelling a booking with wallet and user-linked cash deposits refunds both amounts directly to the user's SPACEIN wallet.
    /// </summary>
    [Fact]
    public async Task SettleWithDetailsAsync_WhenCancelledWithWalletAndCashDepositsWithUser_ShouldRefundBothToWallet()
    {
        var lotId = Guid.NewGuid();
        var walletDeposit = Deposit("VNP_MIX_USER_1");
        var cashDeposit = PaymentTransaction.Create("CASH_MIX_USER_1", 50000m, "cash deposit", PaymentMethod.Cash, PaymentType.BookingDeposit, _bookingId.ToString(), _userId, lotId);
        cashDeposit.MarkAsCompleted("C2", "CASH", "C2", "CASH", "00", DateTime.UtcNow);

        var service = Service("Cancelled", walletDeposit, cashDeposit);

        var result = await service.SettleWithDetailsAsync(_bookingId, 100, "cancel");

        result.WalletRefunded.Should().Be(140000m);
        result.CashRefundQueued.Should().Be(0m);
        result.TotalRefunded.Should().Be(140000m);
        result.RefundChannel.Should().Be("Wallet");
    }

    /// <summary>
    /// Verifies that cancelling a booking with a pending PayOS transaction cancels the PayOS link, marks the local transaction Canceled, and saves.
    /// </summary>
    [Fact]
    public async Task SettleWithDetailsAsync_WhenCancelledWithPendingPayosTransaction_ShouldCancelPayosLinkAndMarkCancelled()
    {
        var completed = Deposit("VNP_DONE_1");
        var pendingPayos = PaymentTransaction.Create(
            "987654321", 90000m, "pending payos",
            PaymentMethod.PayOs, PaymentType.BookingDeposit, _bookingId.ToString(), _userId);
        var payosMock = new Mock<IPayosService>();
        payosMock.Setup(p => p.CancelPaymentLinkAsync(987654321L, "user cancelled", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PayosPaymentLinkInfo("id", 987654321L, 90000, 0, 90000, "CANCELLED", null, null, "user cancelled"));
        var uow = new Mock<IUnitOfWork>();

        _payments.Setup(p => p.GetCompletedByOrderReferenceIdAsync(_bookingId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { completed });
        _payments.Setup(p => p.GetPendingByOrderReferenceIdAsync(_bookingId.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { pendingPayos });
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK-PAYOS", _userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345", "Cancelled", 90000m, false, DateTime.UtcNow));

        var service = new ReservationRefundService(
            _payments.Object, _wallets.Object, _bookings.Object, uow.Object,
            NullLogger<ReservationRefundService>.Instance, payosService: payosMock.Object);

        var result = await service.SettleWithDetailsAsync(_bookingId, 100, "user cancelled");

        result.TotalRefunded.Should().Be(90000m);
        pendingPayos.Status.Should().Be(PaymentStatus.Canceled);
        pendingPayos.FailureReason.Should().Be("user cancelled");
        payosMock.Verify(p => p.CancelPaymentLinkAsync(987654321L, "user cancelled", It.IsAny<CancellationToken>()), Times.Once);
        _payments.Verify(p => p.Update(pendingPayos), Times.Once);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that a PayOS gateway failure while cancelling a pending link logs a warning and still marks the local transaction Canceled.
    /// </summary>
    /// <summary>
    /// Verifies that PayOS failures, including timeouts, preserve deposit refunds and locally settle the pending transaction.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettleWithDetailsAsync_WhenPayosCancelFails_ShouldRefundDepositsAndCancelLocally(bool timeout)
    {
        var completed = Deposit("VNP_TIMEOUT_REFUND");
        var pendingPayos = PaymentTransaction.Create(
            "1122334455", 90000m, "pending payos",
            PaymentMethod.PayOs, PaymentType.BookingDeposit, _bookingId.ToString(), _userId);
        var payosMock = new Mock<IPayosService>();
        payosMock.Setup(p => p.CancelPaymentLinkAsync(1122334455L, "expired", It.IsAny<CancellationToken>()))
            .ThrowsAsync(timeout
                ? new TaskCanceledException("PayOS timeout")
                : new HttpRequestException("PayOS unavailable"));
        var loggerMock = new Mock<ILogger<ReservationRefundService>>();
        var uow = new Mock<IUnitOfWork>();

        _payments.Setup(p => p.GetCompletedByOrderReferenceIdAsync(_bookingId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { completed });
        _payments.Setup(p => p.GetPendingByOrderReferenceIdAsync(_bookingId.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { pendingPayos });
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK-ERR", _userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345", "Expired", 90000m, false, DateTime.UtcNow));

        var service = new ReservationRefundService(
            _payments.Object, _wallets.Object, _bookings.Object, uow.Object,
            loggerMock.Object, payosService: payosMock.Object);

        var result = await service.SettleWithDetailsAsync(_bookingId, 100, "expired");

        result.TotalRefunded.Should().Be(90000m);
        _wallet.Balance.Should().Be(90000m);
        _refunded.Should().Contain("VNP_TIMEOUT_REFUND");
        pendingPayos.Status.Should().Be(PaymentStatus.Expired);
        _payments.Verify(p => p.Update(pendingPayos), Times.Once);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        loggerMock.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("1122334455")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    /// <summary>
    /// Verifies that cancellation requested by the caller propagates out of PayOS link cancellation.
    /// </summary>
    [Fact]
    public async Task SettleWithDetailsAsync_WhenCallerCancels_ShouldPropagateCancellation()
    {
        var pendingPayos = PaymentTransaction.Create(
            "1122334466", 90000m, "pending payos",
            PaymentMethod.PayOs, PaymentType.BookingDeposit, _bookingId.ToString(), _userId);
        var payosMock = new Mock<IPayosService>();
        payosMock.Setup(p => p.CancelPaymentLinkAsync(1122334466L, "expired", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException("Caller cancelled"));
        _payments.Setup(p => p.GetPendingByOrderReferenceIdAsync(_bookingId.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { pendingPayos });
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK-CANCEL", _userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345", "Expired", 90000m, false, DateTime.UtcNow));
        var service = new ReservationRefundService(
            _payments.Object, _wallets.Object, _bookings.Object, Mock.Of<IUnitOfWork>(),
            NullLogger<ReservationRefundService>.Instance, payosService: payosMock.Object);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var act = () => service.SettleWithDetailsAsync(_bookingId, 100, "expired", cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        pendingPayos.Status.Should().Be(PaymentStatus.Pending);
    }

    /// <summary>
    /// Verifies that a transaction returned by the pending query is ignored if it is no longer pending.
    /// </summary>
    [Fact]
    public async Task SettleWithDetailsAsync_WhenRepositoryReturnsNonPendingTransaction_ShouldNotCancelIt()
    {
        var alreadyExpired = PaymentTransaction.Create(
            "1122334477", 90000m, "expired payos",
            PaymentMethod.PayOs, PaymentType.BookingDeposit, _bookingId.ToString(), _userId);
        alreadyExpired.MarkAsExpired("already expired");
        var payosMock = new Mock<IPayosService>();
        _payments.Setup(p => p.GetPendingByOrderReferenceIdAsync(_bookingId.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { alreadyExpired });
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK-STALE", _userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345", "Cancelled", 90000m, false, DateTime.UtcNow));
        var service = new ReservationRefundService(
            _payments.Object, _wallets.Object, _bookings.Object, Mock.Of<IUnitOfWork>(),
            NullLogger<ReservationRefundService>.Instance, payosService: payosMock.Object);

        await service.SettleWithDetailsAsync(_bookingId, 100, "cancelled");

        alreadyExpired.Status.Should().Be(PaymentStatus.Expired);
        payosMock.Verify(p => p.CancelPaymentLinkAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        _payments.Verify(p => p.Update(It.IsAny<PaymentTransaction>()), Times.Never);
    }

    /// <summary>
    /// Verifies that duplicate rows and a repeated settlement cancel the same payment link only once.
    /// </summary>
    [Fact]
    public async Task SettleWithDetailsAsync_WhenSettlementRepeats_ShouldCancelPayosLinkOnlyOnce()
    {
        var pendingPayos = PaymentTransaction.Create(
            "1122334488", 90000m, "pending payos",
            PaymentMethod.PayOs, PaymentType.BookingDeposit, _bookingId.ToString(), _userId);
        var payosMock = new Mock<IPayosService>();
        payosMock.Setup(p => p.CancelPaymentLinkAsync(1122334488L, "cancelled", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PayosPaymentLinkInfo("id", 1122334488L, 90000, 0, 90000, "CANCELLED", null, null, "cancelled"));
        var uow = new Mock<IUnitOfWork>();
        _payments.Setup(p => p.GetPendingByOrderReferenceIdAsync(_bookingId.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { pendingPayos, pendingPayos });
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK-IDEMPOTENT", _userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345", "Cancelled", 90000m, false, DateTime.UtcNow));
        var service = new ReservationRefundService(
            _payments.Object, _wallets.Object, _bookings.Object, uow.Object,
            NullLogger<ReservationRefundService>.Instance, payosService: payosMock.Object);

        await service.SettleWithDetailsAsync(_bookingId, 100, "cancelled");
        await service.SettleWithDetailsAsync(_bookingId, 100, "cancelled");

        pendingPayos.Status.Should().Be(PaymentStatus.Canceled);
        payosMock.Verify(p => p.CancelPaymentLinkAsync(1122334488L, "cancelled", It.IsAny<CancellationToken>()), Times.Once);
        _payments.Verify(p => p.Update(pendingPayos), Times.Once);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that a cancelled booking with zero completed deposits and one pending PayOS transaction cancels the PayOS link and returns zero totals.
    /// </summary>
    [Fact]
    public async Task SettleWithDetailsAsync_WhenZeroCompletedDepositsAndOnePendingPayos_ShouldCancelLinkAndReturnZeroTotals()
    {
        var pendingPayos = PaymentTransaction.Create(
            "555666777", 90000m, "pending payos",
            PaymentMethod.PayOs, PaymentType.BookingDeposit, _bookingId.ToString(), _userId);
        var payosMock = new Mock<IPayosService>();
        var lotGatewayMock = new Mock<IParkingLotGateway>();
        var uow = new Mock<IUnitOfWork>();

        _payments.Setup(p => p.GetPendingByOrderReferenceIdAsync(_bookingId.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { pendingPayos });
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK-PENDING", _userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345", "Cancelled", 90000m, false, DateTime.UtcNow));

        var service = new ReservationRefundService(
            _payments.Object, _wallets.Object, _bookings.Object, uow.Object,
            NullLogger<ReservationRefundService>.Instance, lotGatewayMock.Object, payosMock.Object);

        var result = await service.SettleWithDetailsAsync(_bookingId, 100, "cancelled");

        result.Should().Be(new ReservationRefundResult(0m, 0m, 0m));
        pendingPayos.Status.Should().Be(PaymentStatus.Canceled);
        payosMock.Verify(p => p.CancelPaymentLinkAsync(555666777L, "cancelled", It.IsAny<CancellationToken>()), Times.Once);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        lotGatewayMock.Verify(g => g.NotifyLotRevenueChangedAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that non-PayOS pending transactions and non-numeric PayOS references are cancelled locally without calling PayOS.
    /// </summary>
    [Fact]
    public async Task SettleWithDetailsAsync_WhenPendingNotPayosOrNonNumericRef_ShouldCancelLocallyWithoutCallingPayos()
    {
        var pendingVnpay = PaymentTransaction.Create(
            "VNP_999", 90000m, "pending vnpay",
            PaymentMethod.Vnpay, PaymentType.BookingDeposit, _bookingId.ToString(), _userId);
        var pendingNonNumericPayos = PaymentTransaction.Create(
            "NOT_A_NUMBER", 90000m, "bad ref",
            PaymentMethod.PayOs, PaymentType.BookingDeposit, _bookingId.ToString(), _userId);
        var payosMock = new Mock<IPayosService>();
        var uow = new Mock<IUnitOfWork>();

        _payments.Setup(p => p.GetPendingByOrderReferenceIdAsync(_bookingId.ToString(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { pendingVnpay, pendingNonNumericPayos });
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK-VNP", _userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345", "Cancelled", 90000m, false, DateTime.UtcNow));

        var service = new ReservationRefundService(
            _payments.Object, _wallets.Object, _bookings.Object, uow.Object,
            NullLogger<ReservationRefundService>.Instance, payosService: payosMock.Object);

        var result = await service.SettleWithDetailsAsync(_bookingId, 100, "cancelled");

        result.Should().Be(new ReservationRefundResult(0m, 0m, 0m));
        pendingVnpay.Status.Should().Be(PaymentStatus.Canceled);
        pendingNonNumericPayos.Status.Should().Be(PaymentStatus.Canceled);
        payosMock.Verify(p => p.CancelPaymentLinkAsync(It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        _payments.Verify(p => p.Update(pendingVnpay), Times.Once);
        _payments.Verify(p => p.Update(pendingNonNumericPayos), Times.Once);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
