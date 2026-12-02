using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessPayosWebhook;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayReturn;
using SmartParking.Payment.Application.Features.Payments.Commands.RecordCashPayment;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPayosPaymentByOrderCode;
using SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Tests.UnitTests.TestDoubles;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class PaymentCompletionNotificationTests
{
    [Fact]
    public async Task ProcessPayosWebhook_WhenCompleted_ShouldNotifyServiceOrTopupAppropriately()
    {
        var userId = Guid.NewGuid();
        var paymentRepo = new Mock<IPaymentRepository>();
        var walletRepo = new Mock<IWalletRepository>();
        var uow = new Mock<IUnitOfWork>();
        var payos = new Mock<IPayosService>();
        var notifier = new Mock<INotificationSender>();

        var bookingTx = PaymentTransaction.Create("10001", 60000m, "Dat cho A1", PaymentMethod.PayOs, PaymentType.BookingDeposit, Guid.NewGuid().ToString(), userId);
        paymentRepo.Setup(r => r.GetByReferenceAsync("10001", It.IsAny<CancellationToken>())).ReturnsAsync(bookingTx);
        payos.Setup(p => p.VerifyWebhookDataAsync(It.IsAny<PayosWebhookPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PayosWebhookData(10001, 60000, "Dat cho A1", "123", "REF1", null, "VND", "pl1", "00", "ok"));

        var handler = new ProcessPayosWebhookHandler(
            paymentRepo.Object,
            uow.Object,
            payos.Object,
            CompletionServiceFactory.Create(paymentRepo, uow, walletRepo),
            NullLogger<ProcessPayosWebhookHandler>.Instance,
            notifier.Object);

        await handler.Handle(new ProcessPayosWebhookCommand(new PayosWebhookPayload("00", "ok", null, "sig")), CancellationToken.None);

        notifier.Verify(n => n.SendAsync(
            It.Is<PaymentNotificationMessage>(m =>
                m.UserId == userId &&
                m.Title == "Thanh toán thành công" &&
                m.LinkUrl == "/history" &&
                m.DedupKey == $"payment:{bookingTx.Id}:completed" &&
                m.SendEmail),
            It.IsAny<CancellationToken>()), Times.Once);

        // Topup path
        var wallet = Wallet.Create(userId);
        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var topupTx = PaymentTransaction.Create("10002", 100000m, "Nap vi", PaymentMethod.PayOs, PaymentType.WalletTopup, wallet.Id.ToString(), userId);
        paymentRepo.Setup(r => r.GetByReferenceAsync("10002", It.IsAny<CancellationToken>())).ReturnsAsync(topupTx);
        payos.Setup(p => p.VerifyWebhookDataAsync(It.IsAny<PayosWebhookPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PayosWebhookData(10002, 100000, "Nap vi", "123", "REF2", null, "VND", "pl2", "00", "ok"));

        await handler.Handle(new ProcessPayosWebhookCommand(new PayosWebhookPayload("00", "ok", null, "sig")), CancellationToken.None);

        notifier.Verify(n => n.SendAsync(
            It.Is<PaymentNotificationMessage>(m =>
                m.UserId == userId &&
                m.Title == "Nạp tiền ví thành công" &&
                m.LinkUrl == "/wallet" &&
                m.DedupKey == $"payment:{topupTx.Id}:topup" &&
                !m.SendEmail),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task VnpayIpnAndReturn_WhenCompleted_ShouldSendNotificationEvenIfSenderThrows()
    {
        var userId = Guid.NewGuid();
        var paymentRepo = new Mock<IPaymentRepository>();
        var uow = new Mock<IUnitOfWork>();
        var vnpay = new Mock<IVnpayService>();
        var notifier = new Mock<INotificationSender>();
        notifier.Setup(n => n.SendAsync(It.IsAny<PaymentNotificationMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("notification down"));

        var txIpn = PaymentTransaction.Create("VNP_IPN_1", 50000m, "Phi gui xe", PaymentMethod.Vnpay, PaymentType.SessionFee, userId: userId);
        paymentRepo.Setup(r => r.GetByReferenceAsync("VNP_IPN_1", It.IsAny<CancellationToken>())).ReturnsAsync(txIpn);
        vnpay.Setup(v => v.ValidateCallback(It.IsAny<IDictionary<string, string>>()))
            .Returns(new VnpayCallbackResult(true, true, "VNP_IPN_1", "111", 50000m, "NCB", "B1", "ATM", "00", "00", DateTime.UtcNow, null));

        var ipnHandler = new ProcessVnpayIpnHandler(
            paymentRepo.Object,
            uow.Object,
            vnpay.Object,
            CompletionServiceFactory.Create(paymentRepo, uow),
            NullLogger<ProcessVnpayIpnHandler>.Instance,
            notifier.Object);

        var ipnRes = await ipnHandler.Handle(new ProcessVnpayIpnCommand(new Dictionary<string, string>()), CancellationToken.None);
        ipnRes.RspCode.Should().Be("00");
        notifier.Verify(n => n.SendAsync(
            It.Is<PaymentNotificationMessage>(m => m.DedupKey == $"payment:{txIpn.Id}:completed"),
            It.IsAny<CancellationToken>()), Times.Once);

        var txRet = PaymentTransaction.Create("VNP_RET_1", 80000m, "Phi gui xe", PaymentMethod.Vnpay, PaymentType.SessionFee, userId: userId);
        paymentRepo.Setup(r => r.GetByReferenceAsync("VNP_RET_1", It.IsAny<CancellationToken>())).ReturnsAsync(txRet);
        vnpay.Setup(v => v.ValidateCallback(It.IsAny<IDictionary<string, string>>()))
            .Returns(new VnpayCallbackResult(true, true, "VNP_RET_1", "222", 80000m, "NCB", "B2", "ATM", "00", "00", DateTime.UtcNow, null));

        var retHandler = new ProcessVnpayReturnHandler(
            paymentRepo.Object,
            uow.Object,
            vnpay.Object,
            CompletionServiceFactory.Create(paymentRepo, uow),
            NullLogger<ProcessVnpayReturnHandler>.Instance,
            notifier.Object);

        var retRes = await retHandler.Handle(new ProcessVnpayReturnCommand(new Dictionary<string, string>()), CancellationToken.None);
        retRes!.Status.Should().Be(PaymentStatus.Completed);
        notifier.Verify(n => n.SendAsync(
            It.Is<PaymentNotificationMessage>(m => m.DedupKey == $"payment:{txRet.Id}:completed"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PayosPoll_WhenPaid_ShouldSendNotification()
    {
        var userId = Guid.NewGuid();
        const long orderCode = 20001;
        var paymentRepo = new Mock<IPaymentRepository>();
        var uow = new Mock<IUnitOfWork>();
        var payos = new Mock<IPayosService>();
        var notifier = new Mock<INotificationSender>();

        var tx = PaymentTransaction.Create(orderCode.ToString(), 45000m, "Phi do xe", PaymentMethod.PayOs, PaymentType.SessionFee, userId: userId);
        paymentRepo.Setup(r => r.GetByReferenceAsync(orderCode.ToString(), It.IsAny<CancellationToken>())).ReturnsAsync(tx);
        payos.Setup(p => p.GetPaymentLinkInformationAsync(orderCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PayosPaymentLinkInfo("pl_1", orderCode, 45000, 45000, 0, "PAID", null, null, null));

        var handler = new GetPayosPaymentByOrderCodeHandler(
            paymentRepo.Object,
            uow.Object,
            payos.Object,
            CompletionServiceFactory.Create(paymentRepo, uow),
            NullLogger<GetPayosPaymentByOrderCodeHandler>.Instance,
            notifier.Object);

        var dto = await handler.Handle(new GetPayosPaymentByOrderCodeQuery(orderCode, userId, false), CancellationToken.None);

        dto!.Status.Should().Be(PaymentStatus.Completed);
        notifier.Verify(n => n.SendAsync(
            It.Is<PaymentNotificationMessage>(m => m.DedupKey == $"payment:{tx.Id}:completed"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies that wallet booking payment sends a completion notification only when booking confirmation succeeds.
    /// </summary>
    /// <returns>A task representing the asynchronous test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_ShouldNotifyOnlyWhenConfirmed()
    {
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, 500000m);
        wallet.SetPin("test-hash");

        var walletRepo = new Mock<IWalletRepository>();
        var paymentRepo = new Mock<IPaymentRepository>();
        var bookingGateway = new Mock<IBookingServiceGateway>();
        var uow = new Mock<IUnitOfWork>();
        var notifier = new Mock<INotificationSender>();
        var pinHasher = new Mock<IPinHasher>();
        pinHasher.Setup(h => h.VerifyPin("012345", "test-hash")).Returns(true);

        walletRepo.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        bookingGateway.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingDetails(bookingId, "BK-10", userId, lotId, Guid.NewGuid(), "A1", "51A-1", "Pending", 50000m, false, DateTime.UtcNow.AddMinutes(10)));

        // Uncertain -> no notification
        bookingGateway.Setup(b => b.ConfirmBookingWithOutcomeAsync(bookingId, It.IsAny<Guid>(), 50000, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingConfirmationResult(BookingConfirmationStatus.Uncertain, "timeout"));

        var handler = new PayBookingWithWalletCommandHandler(
            walletRepo.Object,
            paymentRepo.Object,
            bookingGateway.Object,
            uow.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance,
            pinHasher.Object,
            notificationSender: notifier.Object);

        var uncertainRes = await handler.Handle(new PayBookingWithWalletCommand(userId, bookingId, Pin: "012345"), CancellationToken.None);
        uncertainRes.Status.Should().Be("Confirming");
        notifier.Verify(n => n.SendAsync(It.IsAny<PaymentNotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);

        // Confirmed -> sends notification
        bookingGateway.Setup(b => b.ConfirmBookingWithOutcomeAsync(bookingId, It.IsAny<Guid>(), 50000, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingConfirmationResult(BookingConfirmationStatus.Confirmed, "ok"));

        var confirmedRes = await handler.Handle(new PayBookingWithWalletCommand(userId, bookingId, Pin: "012345"), CancellationToken.None);
        confirmedRes.Status.Should().Be("Completed");
        notifier.Verify(n => n.SendAsync(
            It.Is<PaymentNotificationMessage>(m => m.UserId == userId && m.DedupKey == $"payment:{confirmedRes.PaymentId}:completed"),
            It.IsAny<CancellationToken>()), Times.Once);

        // Reconciled pendingReconcile path -> sends notification
        var pendingReconcile = PaymentTransaction.Create("PAY_REC_1", 50000m, "Pay", PaymentMethod.Wallet, PaymentType.BookingDeposit, bookingId.ToString(), userId, lotId);
        pendingReconcile.MarkAsCompleted("PAY_REC_1", "WALLET", "PAY_REC_1", "INTERNAL_WALLET", "00", DateTime.UtcNow);
        pendingReconcile.MarkPendingBookingReconciliation("timeout");
        paymentRepo.Setup(r => r.GetCompletedByOrderReferenceIdAsync(bookingId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { pendingReconcile });
        bookingGateway.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingDetails(bookingId, "BK-10", userId, lotId, Guid.NewGuid(), "A1", "51A-1", "Confirmed", 50000m, false, DateTime.UtcNow.AddMinutes(10)));

        var reconciledRes = await handler.Handle(new PayBookingWithWalletCommand(userId, bookingId, Pin: "012345"), CancellationToken.None);
        reconciledRes.Status.Should().Be("Completed");
        notifier.Verify(n => n.SendAsync(
            It.Is<PaymentNotificationMessage>(m => m.DedupKey == $"payment:{pendingReconcile.Id}:completed"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RecordCashPayment_ShouldNotifyOnlyWhenTransactionHasUserId()
    {
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        var paymentRepo = new Mock<IPaymentRepository>();
        var bookingGateway = new Mock<IBookingServiceGateway>();
        var lotGateway = new Mock<IParkingLotGateway>();
        var sessionGateway = new Mock<ISessionGateway>();
        var uow = new Mock<IUnitOfWork>();
        var notifier = new Mock<INotificationSender>();

        lotGateway.Setup(l => l.IsStaffOnDutyAsync(staffId, lotId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        bookingGateway.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingDetails(bookingId, "BK-CASH", ownerId, lotId, Guid.NewGuid(), "A1", "51A-1", "Pending", 90000m, false, DateTime.UtcNow.AddMinutes(10)));
        bookingGateway.Setup(b => b.ConfirmBookingWithOutcomeAsync(bookingId, It.IsAny<Guid>(), 90000, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingConfirmationResult(BookingConfirmationStatus.Confirmed, "ok"));
        sessionGateway.Setup(s => s.GetSessionFeeInfoAsync(sessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionFeeInfo(lotId, 30000m));

        var handler = new RecordCashPaymentHandler(
            paymentRepo.Object,
            bookingGateway.Object,
            lotGateway.Object,
            sessionGateway.Object,
            uow.Object,
            NullLogger<RecordCashPaymentHandler>.Instance,
            notificationSender: notifier.Object);

        // Authenticated booking cash payment -> sends notification
        var bookingCash = await handler.Handle(
            new RecordCashPaymentCommand(bookingId.ToString(), PaymentType.BookingDeposit, 90000m, lotId, staffId, false, false, true),
            CancellationToken.None);
        notifier.Verify(n => n.SendAsync(
            It.Is<PaymentNotificationMessage>(m => m.UserId == ownerId && m.DedupKey == $"payment:{bookingCash.PaymentId}:completed"),
            It.IsAny<CancellationToken>()), Times.Once);

        // Walk-in session cash payment (UserId is null) -> skips notification
        await handler.Handle(
            new RecordCashPaymentCommand(sessionId.ToString(), PaymentType.SessionFee, 30000m, lotId, staffId, false, false, true),
            CancellationToken.None);
        notifier.VerifyNoOtherCalls();
    }
}
