using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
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
}
