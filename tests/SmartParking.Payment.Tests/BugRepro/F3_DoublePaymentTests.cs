// Bug F3: a reservation that already has a Completed payment must reject a second payment (either order).
// Expected: wallet pay after VNPay-completed is rejected without charging; VNPay URL after wallet-paid is rejected without a new transaction.
// Owner must change: PayBookingWithWalletCommandHandler.cs:67-72 (caoducphat) and CreateVnpayPaymentUrlHandler.cs:41-57 (Bui Tan Hung).
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;
using SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.BugRepro;

public class F3_DoublePaymentTests
{
    private static PaymentTransaction CompletedDeposit(Guid bookingId, Guid userId, PaymentMethod method)
    {
        var tx = PaymentTransaction.Create("PAID_" + Guid.NewGuid().ToString("N")[..8], 90000m, "deposit",
            method, PaymentType.BookingDeposit, bookingId.ToString(), userId);
        tx.MarkAsCompleted("1", "NCB", "1", "ATM", "00", DateTime.UtcNow);
        return tx;
    }

    private static Mock<IPaymentRepository> RepoReturning(PaymentTransaction existing)
    {
        // Every lookup shape returns the existing payment so the test does not depend on which query the fix uses.
        var repo = new Mock<IPaymentRepository>();
        repo.Setup(r => r.GetByOrderReferenceIdAsync(existing.OrderReferenceId!, It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        repo.Setup(r => r.GetLatestByOrderReferenceIdAndTypeAsync(existing.OrderReferenceId!, It.IsAny<PaymentType>(), It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        repo.Setup(r => r.GetCompletedByOrderReferenceIdAsync(existing.OrderReferenceId!, It.IsAny<PaymentType>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { existing });
        return repo;
    }

    /// <summary>Confirms that a prior VNPay payment prevents a wallet debit.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WhenReservationAlreadyHasCompletedVnpayPayment_ShouldRejectWithoutCharging()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(500000m);
        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var gateway = new Mock<IBookingServiceGateway>();
        gateway.Setup(g => g.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(bookingId, "BK-1", userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345",
                "Pending", 90000m, false, DateTime.UtcNow.AddMinutes(10)));
        gateway.Setup(g => g.ConfirmBookingAsync(bookingId, It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var paymentRepo = RepoReturning(CompletedDeposit(bookingId, userId, PaymentMethod.Vnpay));
        var handler = new PayBookingWithWalletCommandHandler(walletRepo.Object, paymentRepo.Object, gateway.Object,
            new Mock<IUnitOfWork>().Object, NullLogger<PayBookingWithWalletCommandHandler>.Instance, Mock.Of<IPinHasher>());

        // Act
        var act = () => handler.Handle(new PayBookingWithWalletCommand(userId, bookingId), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<Exception>("the reservation is already paid through VNPay");
        wallet.Balance.Should().Be(500000m, "the wallet must not be charged a second time");
    }

    [Fact]
    public async Task CreateVnpayUrl_WhenReservationAlreadyPaidByWallet_ShouldRejectWithoutNewTransaction()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var paymentRepo = RepoReturning(CompletedDeposit(bookingId, userId, PaymentMethod.Wallet));
        var vnpay = new Mock<IVnpayService>();
        vnpay.Setup(x => x.CreatePaymentUrl(It.IsAny<VnpayPaymentRequest>())).Returns("https://vnpay.test/pay");
        var handler = BugReproFactory.Create<CreateVnpayPaymentUrlHandler>(paymentRepo.Object, vnpay.Object);
        var command = new CreateVnpayPaymentUrlCommand(90000m, "deposit", PaymentType.BookingDeposit,
            bookingId.ToString(), userId, "127.0.0.1");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<Exception>("the reservation is already paid from the wallet");
        paymentRepo.Verify(p => p.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
