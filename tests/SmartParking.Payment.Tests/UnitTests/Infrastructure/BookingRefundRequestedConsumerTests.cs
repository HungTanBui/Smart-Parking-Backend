using FluentAssertions;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Infrastructure.Consumers;
using SmartParking.Shared.Contracts.Events.Booking;
using Xunit;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

/// <summary>
/// Booking refunds go to the payer's wallet, for the amount Payment itself recorded, at most once per payment.
/// </summary>
public sealed class BookingRefundRequestedConsumerTests : IAsyncLifetime
{
    private readonly Mock<IPaymentRepository> _payments = new();
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Guid _reservationId = Guid.NewGuid();
    private readonly Guid _payerId = Guid.NewGuid();
    private ServiceProvider _provider = null!;
    private ITestHarness _harness = null!;

    public async Task InitializeAsync()
    {
        _provider = new ServiceCollection()
            .AddLogging()
            .AddScoped(_ => _payments.Object)
            .AddScoped(_ => _wallets.Object)
            .AddScoped(_ => _unitOfWork.Object)
            .AddMassTransitTestHarness(x => x.AddConsumer<BookingRefundRequestedConsumer>())
            .BuildServiceProvider(true);
        _harness = _provider.GetRequiredService<ITestHarness>();
        _harness.TestTimeout = TimeSpan.FromSeconds(15);
        _harness.TestInactivityTimeout = TimeSpan.FromSeconds(1);
        await _harness.Start();
    }

    public async Task DisposeAsync()
    {
        await _harness.Stop();
        await _provider.DisposeAsync();
    }

    private PaymentTransaction Payment(decimal amount = 50_000, PaymentType type = PaymentType.BookingDeposit, bool completed = true, string? orderRef = null)
    {
        var tx = PaymentTransaction.Create("TXN-1", amount, "Đặt chỗ", PaymentMethod.Wallet, type, orderRef ?? _reservationId.ToString(), _payerId);
        if (completed)
        {
            tx.MarkAsCompleted("TXN-1", "WALLET", "TXN-1", "INTERNAL_WALLET", "00", DateTime.UtcNow);
        }
        _payments.Setup(p => p.GetByIdAsync(tx.Id, It.IsAny<CancellationToken>())).ReturnsAsync(tx);
        return tx;
    }

    private async Task Refund(Guid paymentId, decimal amount = 50_000, Guid? userId = null)
    {
        await _harness.Bus.Publish(new BookingRefundRequested(_reservationId, paymentId, userId ?? _payerId, amount, "SLOT_UNAVAILABLE"));
        (await _harness.Consumed.Any<BookingRefundRequested>()).Should().BeTrue();
        await _harness.InactivityTask;
    }

    private int RefundedEvents() => _harness.Published.Select<BookingRefundedEvent>().Count();

    [Fact]
    public async Task CreditsThePayersWallet_AndRecordsARefundReferencingThePayment()
    {
        var tx = Payment();
        var wallet = Wallet.Create(_payerId, 10_000m);
        _wallets.Setup(w => w.GetByUserIdAsync(_payerId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        WalletTransaction? recorded = null;
        _wallets.Setup(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<WalletTransaction, CancellationToken>((t, _) => recorded = t);

        await Refund(tx.Id);

        wallet.Balance.Should().Be(60_000m);
        recorded!.TransactionType.Should().Be(WalletTransactionType.Refund);
        recorded.ReferenceId.Should().Be(tx.Id.ToString());
        recorded.Amount.Should().Be(50_000m);
        recorded.BalanceBefore.Should().Be(10_000m);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _harness.Published.Select<BookingRefundedEvent>().Should().ContainSingle(m =>
            m.Context!.Message.PaymentId == tx.Id && m.Context!.Message.UserId == _payerId && m.Context!.Message.Amount == 50_000m);
    }

    [Fact]
    public async Task PayerWithoutAWallet_GetsOneCreated()
    {
        var tx = Payment();
        Wallet? created = null;
        _wallets.Setup(w => w.AddAsync(It.IsAny<Wallet>(), It.IsAny<CancellationToken>()))
            .Callback<Wallet, CancellationToken>((w, _) => created = w);

        await Refund(tx.Id);

        created!.UserId.Should().Be(_payerId);
        created.Balance.Should().Be(50_000m);
    }

    [Fact]
    public async Task AlreadyRefunded_OnlyAnnouncesItAgain()
    {
        var tx = Payment();
        _wallets.Setup(w => w.HasRefundForReferenceAsync(tx.Id.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await Refund(tx.Id);

        _wallets.Verify(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        RefundedEvents().Should().Be(1);
    }

    [Fact]
    public async Task UsesPaymentsOwnRecord_NotTheUserOrAmountInTheMessage()
    {
        var tx = Payment();
        var wallet = Wallet.Create(_payerId);
        _wallets.Setup(w => w.GetByUserIdAsync(_payerId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);

        await Refund(tx.Id, userId: Guid.NewGuid());

        _wallets.Verify(w => w.GetByUserIdAsync(_payerId, It.IsAny<CancellationToken>()), Times.Once);
        wallet.Balance.Should().Be(50_000m);
    }

    public static TheoryData<string> Mismatches => new() { "amount", "type", "pending", "reservation", "unknown" };

    [Theory]
    [MemberData(nameof(Mismatches))]
    public async Task RequestThatDoesNotMatchACompletedBookingPayment_RefundsNothing(string mismatch)
    {
        var paymentId = mismatch switch
        {
            "amount" => Payment().Id,
            "type" => Payment(type: PaymentType.SessionFee).Id,
            "pending" => Payment(completed: false).Id,
            "reservation" => Payment(orderRef: Guid.NewGuid().ToString()).Id,
            _ => Guid.NewGuid()
        };

        await Refund(paymentId, amount: mismatch == "amount" ? 99_000 : 50_000);

        _wallets.Verify(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        RefundedEvents().Should().Be(0);
    }
}
