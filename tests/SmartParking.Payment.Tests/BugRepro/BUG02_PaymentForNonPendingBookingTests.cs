// Bug BUG-02 (Payment side): paying for a booking that is no longer Pending must not succeed silently.
// Expected: VNPay URL refused when booking is Cancelled/Expired/Confirmed; a deposit that completes for a non-Pending booking is refunded to the wallet.
// Owner must change: CreateVnpayPaymentUrlHandler.cs:41-57 (Bui Tan Hung) and PaymentCompletionService.cs:58-91 (nguyenhongduy1122-ui);
// consumer PaymentReservationConsumers.cs:46-52 (caoducphat) is the Booking-lane half. If the owner puts the refund in Booking, adjust the second test.
using FluentAssertions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "BUG-02")]
public class BUG02_PaymentForNonPendingBookingTests
{
    private static Mock<IBookingServiceGateway> GatewayWithStatus(Guid bookingId, Guid userId, string status)
    {
        var gateway = new Mock<IBookingServiceGateway>();
        gateway.Setup(g => g.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(bookingId, "BK-2", userId, Guid.NewGuid(), Guid.NewGuid(), "A-02", "51F-67890",
                status, 90000m, false, DateTime.UtcNow.AddMinutes(10)));
        return gateway;
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("Expired")]
    [InlineData("Confirmed")]
    public async Task CreateVnpayUrl_WhenBookingIsNotPending_ShouldReject(string bookingStatus)
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var paymentRepo = new Mock<IPaymentRepository>();
        var vnpay = new Mock<IVnpayService>();
        vnpay.Setup(x => x.CreatePaymentUrl(It.IsAny<VnpayPaymentRequest>())).Returns("https://vnpay.test/pay");
        var gateway = GatewayWithStatus(bookingId, userId, bookingStatus);
        var handler = BugReproFactory.Create<CreateVnpayPaymentUrlHandler>(paymentRepo.Object, vnpay.Object, gateway.Object);
        var command = new CreateVnpayPaymentUrlCommand(90000m, "deposit", PaymentType.BookingDeposit,
            bookingId.ToString(), userId, "127.0.0.1");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<Exception>($"a VNPay link must not be created for a {bookingStatus} booking");
        paymentRepo.Verify(p => p.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CompleteAsync_WhenDepositCompletesForCancelledBooking_ShouldRefundWallet()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        var walletRepo = new Mock<IWalletRepository>();
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var gateway = GatewayWithStatus(bookingId, userId, "Cancelled");
        var service = BugReproFactory.Create<PaymentCompletionService>(
            walletRepo.Object, gateway.Object, new Mock<IPaymentRepository>().Object);
        var tx = PaymentTransaction.Create("REF_BUG02", 90000m, "deposit", PaymentMethod.Vnpay,
            PaymentType.BookingDeposit, bookingId.ToString(), userId);
        var details = new PaymentCompletionDetails("1", "NCB", "1", "ATM", "00", DateTime.UtcNow, "deposit");

        // Act
        await service.CompleteAsync(tx, details);

        // Assert
        wallet.Balance.Should().Be(90000m, "money taken for a cancelled booking must go back to the wallet");
    }
}
