using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Infrastructure.Services;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class NotificationGrpcSenderTests
{
    private static AsyncUnaryCall<SendNotificationResponse> Unary(SendNotificationResponse response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    private static AsyncUnaryCall<SendNotificationResponse> FailedUnary(Exception ex) =>
        new(Task.FromException<SendNotificationResponse>(ex), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    [Fact]
    public async Task SendAsync_WithValidMessage_ShouldMapAllFieldsAndInvokeGrpc()
    {
        var client = new Mock<NotificationGrpc.NotificationGrpcClient>();
        SendNotificationRequest? captured = null;
        client.Setup(c => c.SendAsync(
                It.IsAny<SendNotificationRequest>(),
                null,
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<SendNotificationRequest, Metadata?, DateTime?, CancellationToken>((req, _, _, _) => captured = req)
            .Returns(Unary(new SendNotificationResponse { NotificationId = Guid.NewGuid().ToString(), Created = true }));

        var sender = new NotificationGrpcSender(client.Object, NullLogger<NotificationGrpcSender>.Instance);
        var userId = Guid.NewGuid();
        var message = new PaymentNotificationMessage(
            UserId: userId,
            Category: "Payment",
            Title: "Thanh toán thành công",
            Body: "Bạn đã thanh toán 50.000 đ.",
            LinkUrl: "/history",
            ReferenceId: "ref-1",
            DedupKey: "payment:1:completed",
            SendEmail: true,
            SendPush: true,
            Priority: "High");

        await sender.SendAsync(message, CancellationToken.None);

        captured.Should().NotBeNull();
        captured!.UserId.Should().Be(userId.ToString());
        captured.Category.Should().Be("Payment");
        captured.Title.Should().Be("Thanh toán thành công");
        captured.Body.Should().Be("Bạn đã thanh toán 50.000 đ.");
        captured.LinkUrl.Should().Be("/history");
        captured.ReferenceId.Should().Be("ref-1");
        captured.DedupKey.Should().Be("payment:1:completed");
        captured.SendEmail.Should().BeTrue();
        captured.SendPush.Should().BeTrue();
        captured.Priority.Should().Be("High");
    }

    [Fact]
    public async Task SendAsync_WithNullOptionalFieldsAndBlankPriority_ShouldFallbackSafely()
    {
        var client = new Mock<NotificationGrpc.NotificationGrpcClient>();
        SendNotificationRequest? captured = null;
        client.Setup(c => c.SendAsync(
                It.IsAny<SendNotificationRequest>(),
                null,
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<SendNotificationRequest, Metadata?, DateTime?, CancellationToken>((req, _, _, _) => captured = req)
            .Returns(Unary(new SendNotificationResponse { Created = true }));

        var sender = new NotificationGrpcSender(client.Object, NullLogger<NotificationGrpcSender>.Instance);
        var message = new PaymentNotificationMessage(
            UserId: Guid.NewGuid(),
            Category: "Payment",
            Title: "Test",
            Body: "Body",
            LinkUrl: null,
            ReferenceId: null,
            DedupKey: "k1",
            SendEmail: false,
            SendPush: false,
            Priority: " ");

        await sender.SendAsync(message, CancellationToken.None);

        captured.Should().NotBeNull();
        captured!.LinkUrl.Should().BeEmpty();
        captured.ReferenceId.Should().BeEmpty();
        captured.Priority.Should().Be("Normal");
    }

    [Fact]
    public async Task SendAsync_WithEmptyUserId_ShouldSkipGrpcCall()
    {
        var client = new Mock<NotificationGrpc.NotificationGrpcClient>();
        var sender = new NotificationGrpcSender(client.Object, NullLogger<NotificationGrpcSender>.Instance);

        await sender.SendAsync(new PaymentNotificationMessage(
            Guid.Empty, "Payment", "T", "B", null, null, "k", false));

        client.Verify(c => c.SendAsync(
            It.IsAny<SendNotificationRequest>(),
            null,
            It.IsAny<DateTime?>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendAsync_WithNullMessage_ShouldThrowArgumentNullException()
    {
        var client = new Mock<NotificationGrpc.NotificationGrpcClient>();
        var sender = new NotificationGrpcSender(client.Object, NullLogger<NotificationGrpcSender>.Instance);

        var act = () => sender.SendAsync(null!);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public async Task SendAsync_WhenGrpcUnavailableOrTimedOut_ShouldLogWarningAndSwallow()
    {
        var client = new Mock<NotificationGrpc.NotificationGrpcClient>();
        var logger = new Mock<ILogger<NotificationGrpcSender>>();
        var sender = new NotificationGrpcSender(client.Object, logger.Object);
        var msg = new PaymentNotificationMessage(Guid.NewGuid(), "Payment", "T", "B", "/history", null, "k", true);

        client.Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(FailedUnary(new RpcException(new Status(StatusCode.Unavailable, "down"))));
        await sender.SendAsync(msg, CancellationToken.None);

        client.Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(FailedUnary(new TaskCanceledException("gRPC deadline exceeded")));
        await sender.SendAsync(msg, CancellationToken.None);

        logger.Verify(l => l.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Exactly(2));
    }

    [Fact]
    public async Task SendAsync_WhenCallerCancels_ShouldPropagateOperationCanceledException()
    {
        var client = new Mock<NotificationGrpc.NotificationGrpcClient>();
        var cts = new CancellationTokenSource();
        cts.Cancel();

        client.Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), null, It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(FailedUnary(new OperationCanceledException(cts.Token)));

        var sender = new NotificationGrpcSender(client.Object, NullLogger<NotificationGrpcSender>.Instance);
        var msg = new PaymentNotificationMessage(Guid.NewGuid(), "Payment", "T", "B", "/history", null, "k", true);

        var act = () => sender.SendAsync(msg, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void PaymentNotifications_Factories_ShouldCoverAllCases()
    {
        var anonymous = PaymentTransaction.Create("REF_ANON", 50000m, "Walk-in");
        PaymentNotifications.PaymentCompleted(anonymous).Should().BeNull();
        PaymentNotifications.WalletTopupCompleted(anonymous).Should().BeNull();

        var emptyUserTx = PaymentTransaction.Create("REF_EMPTY", 50000m, "Empty", userId: Guid.Empty);
        PaymentNotifications.PaymentCompleted(emptyUserTx).Should().BeNull();
        PaymentNotifications.WalletTopupCompleted(emptyUserTx).Should().BeNull();

        var userId = Guid.NewGuid();
        var topup = PaymentTransaction.Create("REF_TOP", 150000m, "Nap vi", PaymentMethod.PayOs, PaymentType.WalletTopup, userId: userId);
        PaymentNotifications.PaymentCompleted(topup).Should().BeNull();

        var topupMsg = PaymentNotifications.ForCompletedTransaction(topup);
        topupMsg.Should().NotBeNull();
        topupMsg!.Title.Should().Be("Nạp tiền ví thành công");
        topupMsg.Body.Should().Contain("150.000 đ");
        topupMsg.LinkUrl.Should().Be("/wallet");
        topupMsg.DedupKey.Should().Be($"payment:{topup.Id}:topup");
        topupMsg.SendEmail.Should().BeFalse();
        topupMsg.SendPush.Should().BeTrue();

        var longInfo = new string('A', 150);
        var sessionTx = PaymentTransaction.Create("REF_SES", 75000m, longInfo, PaymentMethod.Vnpay, PaymentType.SessionFee, orderReferenceId: null, userId: userId);
        var sessionMsg = PaymentNotifications.ForCompletedTransaction(sessionTx);
        sessionMsg.Should().NotBeNull();
        sessionMsg!.Title.Should().Be("Thanh toán thành công");
        sessionMsg.Body.Should().Contain("75.000 đ");
        sessionMsg.Body.Should().Contain(new string('A', 120));
        sessionMsg.Body.Should().NotContain(new string('A', 121));
        sessionMsg.LinkUrl.Should().Be("/history");
        sessionMsg.ReferenceId.Should().Be(sessionTx.Id.ToString());
        sessionMsg.DedupKey.Should().Be($"payment:{sessionTx.Id}:completed");
        sessionMsg.SendEmail.Should().BeTrue();
        sessionMsg.SendPush.Should().BeTrue();

        var orderTx = PaymentTransaction.Create("REF_BK", 50000m, "   ", PaymentMethod.Wallet, PaymentType.BookingDeposit, orderReferenceId: "BK-1", userId: userId);
        var orderMsg = PaymentNotifications.PaymentCompleted(orderTx);
        orderMsg.Should().NotBeNull();
        orderMsg!.ReferenceId.Should().Be("BK-1");

        var sessionId = Guid.NewGuid();
        var r1 = PaymentNotifications.DebtReminder(userId, sessionId, "SES-01", 40000, "r1");
        r1.Priority.Should().Be("Normal");
        r1.DedupKey.Should().Be($"debt:{sessionId}:r1");
        r1.Body.Should().Contain("40.000 đ");
        r1.SendEmail.Should().BeTrue();
        r1.SendPush.Should().BeTrue();

        var r2 = PaymentNotifications.DebtReminder(userId, sessionId, "", 40000, " R2 ");
        r2.Priority.Should().Be("Normal");
        r2.DedupKey.Should().Be($"debt:{sessionId}:r2");
        r2.Body.Should().Contain("Nhắc lần 2");

        var r3 = PaymentNotifications.DebtReminder(userId, sessionId, "SES-01", 40000, "r3");
        r3.Priority.Should().Be("High");
        r3.DedupKey.Should().Be($"debt:{sessionId}:r3");
        r3.Body.Should().Contain("Thông báo cuối");

        var invalidAct = () => PaymentNotifications.DebtReminder(userId, sessionId, "SES-01", 40000, "r4");
        invalidAct.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task SendSafeAsync_ShouldHandleNullsFailuresAndCancellation()
    {
        INotificationSender? nullSender = null;
        await nullSender.SendSafeAsync(new PaymentNotificationMessage(Guid.NewGuid(), "Payment", "T", "B", "/history", null, "k", true));

        var senderMock = new Mock<INotificationSender>();
        await senderMock.Object.SendSafeAsync(null);
        senderMock.Verify(s => s.SendAsync(It.IsAny<PaymentNotificationMessage>(), It.IsAny<CancellationToken>()), Times.Never);

        var msg = new PaymentNotificationMessage(Guid.NewGuid(), "Payment", "T", "B", "/history", null, "k", true);
        senderMock.Setup(s => s.SendAsync(msg, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var logger = new Mock<ILogger>();
        await senderMock.Object.SendSafeAsync(msg, logger.Object, CancellationToken.None);

        logger.Verify(l => l.Log(
            LogLevel.Warning,
            It.IsAny<EventId>(),
            It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);

        var cts = new CancellationTokenSource();
        cts.Cancel();
        senderMock.Setup(s => s.SendAsync(msg, It.IsAny<CancellationToken>())).ThrowsAsync(new OperationCanceledException(cts.Token));
        var act = () => senderMock.Object.SendSafeAsync(msg, logger.Object, cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
