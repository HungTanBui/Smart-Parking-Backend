// Bug F1 (Payment side): a WalletTopup payment carrying a reservation id must never confirm that reservation.
// Expected: top-up with a reservation OrderReferenceId is rejected, and completing it publishes no reservation payment event.
// Owner must change: CreateVnpayPaymentUrlHandler.cs:41-57 (Bui Tan Hung) and the publish in PaymentCompletionService.cs:76-91 (nguyenhongduy1122-ui);
// PaymentRepository.cs:55-60 (Bui Tan Hung) only looks up by order reference and is not the publisher.
using FluentAssertions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Events.Payment;

namespace SmartParking.Payment.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "F1")]
public class F1_TopupReservationTests
{
    [Fact]
    public async Task CreateVnpayUrl_WhenWalletTopupCarriesReservationReference_ShouldReject()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var paymentRepo = new Mock<IPaymentRepository>();
        var vnpay = new Mock<IVnpayService>();
        vnpay.Setup(x => x.CreatePaymentUrl(It.IsAny<VnpayPaymentRequest>())).Returns("https://vnpay.test/pay");
        var wallet = Wallet.Create(userId);
        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var handler = BugReproFactory.Create<CreateVnpayPaymentUrlHandler>(paymentRepo.Object, vnpay.Object, walletRepo.Object);

        var command = new CreateVnpayPaymentUrlCommand(
            Amount: 90000m, OrderInfo: "topup", PaymentType: PaymentType.WalletTopup,
            OrderReferenceId: reservationId.ToString(), UserId: userId, IpAddress: "127.0.0.1");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<Exception>(
            "a WalletTopup must reference the wallet of the user, never a reservation id");
        paymentRepo.Verify(p => p.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CompleteAsync_WhenWalletTopupCarriesReservationReference_ShouldNotPublishReservationPayment()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var publisher = new Mock<IPaymentEventPublisher>();
        var service = BugReproFactory.Create<PaymentCompletionService>(
            walletRepo.Object, publisher.Object, new Mock<IPaymentRepository>().Object);
        var tx = PaymentTransaction.Create("REF_F1", 90000m, "topup", PaymentMethod.Vnpay,
            PaymentType.WalletTopup, reservationId.ToString(), userId);
        var details = new PaymentCompletionDetails("1", "NCB", "1", "ATM", "00", DateTime.UtcNow, "topup");

        // Act
        try { await service.CompleteAsync(tx, details); } catch (Exception) { /* rejecting the completion is also a valid fix */ }

        // Assert
        publisher.Verify(p => p.PublishPaymentSucceededAsync(
            It.Is<PaymentSucceededEvent>(e => e.OrderReferenceId == reservationId.ToString()),
            It.IsAny<CancellationToken>()), Times.Never,
            "Booking confirms the reservation from this event, so a top-up must not emit it");
    }
}
