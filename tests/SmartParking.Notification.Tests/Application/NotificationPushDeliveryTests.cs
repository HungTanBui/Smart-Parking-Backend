using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.Features.Notifications.Commands.SendNotification;
using SmartParking.Notification.Application.Features.Push;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;

namespace SmartParking.Notification.Tests.Application;

public class NotificationPushDeliveryTests
{
    private readonly FakeNotificationRepository _repo = new();
    private readonly Mock<IPushSender> _sender = new();

    public NotificationPushDeliveryTests()
    {
        _sender.Setup(s => s.Platform).Returns(PushPlatform.WebPush);
        _sender.Setup(s => s.IsConfigured).Returns(true);
    }

    private NotificationPushDelivery Delivery(params IPushSender[] senders) =>
        new(_repo, _repo, senders.Length == 0 ? [_sender.Object] : senders, TimeProvider.System, NullLogger<NotificationPushDelivery>.Instance);

    private UserNotification AddNotification(
        Guid userId,
        PushDeliveryStatus pushStatus = PushDeliveryStatus.Pending,
        NotificationPriority priority = NotificationPriority.Normal)
    {
        var n = UserNotification.Create(
            userId,
            NotificationCategory.Booking,
            "Title",
            "Body",
            "/bookings/1",
            "1",
            Guid.NewGuid().ToString(),
            EmailDeliveryStatus.NotRequested,
            DateTime.UtcNow,
            pushStatus,
            priority);
        _repo.Rows.Add(n);
        return n;
    }

    private UserPushDevice AddDevice(Guid userId, PushPlatform platform = PushPlatform.WebPush)
    {
        var d = UserPushDevice.Create(
            userId,
            platform,
            $"https://fcm.googleapis.com/fcm/send/{Guid.NewGuid()}",
            "dGVzdC1rZXk",
            "dGVzdC1hdXRo",
            "Chrome",
            DateTime.UtcNow);
        _repo.PushDevices.Add(d);
        return d;
    }

    [Fact]
    public async Task DeliverAsync_WhenNotificationMissing_ReturnsNull()
    {
        (await Delivery().DeliverAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
    }

    [Theory]
    [InlineData(PushDeliveryStatus.NotRequested)]
    [InlineData(PushDeliveryStatus.Sent)]
    [InlineData(PushDeliveryStatus.Disabled)]
    public async Task DeliverAsync_WhenNotPending_ReturnsExistingStatusWithoutSending(PushDeliveryStatus status)
    {
        var n = AddNotification(Guid.NewGuid(), pushStatus: status);

        var result = await Delivery().DeliverAsync(n.Id, CancellationToken.None);

        result.Should().Be(status);
        _sender.Verify(s => s.SendAsync(It.IsAny<UserPushDevice>(), It.IsAny<PushMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeliverAsync_WhenPushDisabledAndNormalPriority_MarksDisabled()
    {
        var userId = Guid.NewGuid();
        _repo.Preferences.Add(NotificationPreference.Create(userId, emailEnabled: true, DateTime.UtcNow, pushEnabled: false));
        AddDevice(userId);
        var n = AddNotification(userId, PushDeliveryStatus.Pending, NotificationPriority.Normal);

        var result = await Delivery().DeliverAsync(n.Id, CancellationToken.None);

        result.Should().Be(PushDeliveryStatus.Disabled);
        n.PushStatus.Should().Be(PushDeliveryStatus.Disabled);
    }

    [Fact]
    public async Task DeliverAsync_WhenPushDisabledButHighPriority_SendsToActiveDevice()
    {
        var userId = Guid.NewGuid();
        _repo.Preferences.Add(NotificationPreference.Create(userId, emailEnabled: true, DateTime.UtcNow, pushEnabled: false));
        AddDevice(userId);
        var n = AddNotification(userId, PushDeliveryStatus.Pending, NotificationPriority.High);
        _sender.Setup(s => s.SendAsync(It.IsAny<UserPushDevice>(), It.IsAny<PushMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PushDeliveryOutcome.Sent);

        var result = await Delivery().DeliverAsync(n.Id, CancellationToken.None);

        result.Should().Be(PushDeliveryStatus.Sent);
    }

    [Fact]
    public async Task DeliverAsync_WhenNoActiveDevices_MarksSkipped()
    {
        var n = AddNotification(Guid.NewGuid());

        var result = await Delivery().DeliverAsync(n.Id, CancellationToken.None);

        result.Should().Be(PushDeliveryStatus.Skipped);
    }

    [Fact]
    public async Task DeliverAsync_WhenNoConfiguredSenderForDevicePlatform_MarksSkipped()
    {
        var userId = Guid.NewGuid();
        AddDevice(userId, PushPlatform.WebPush);
        var n = AddNotification(userId);
        _sender.Setup(s => s.IsConfigured).Returns(false);

        var result = await Delivery().DeliverAsync(n.Id, CancellationToken.None);

        result.Should().Be(PushDeliveryStatus.Skipped);
    }

    [Fact]
    public async Task DeliverAsync_MixedOutcomes_MarksSentAndDeactivatesInvalidDevice()
    {
        var userId = Guid.NewGuid();
        var invalidDevice = AddDevice(userId);
        var goodDevice = AddDevice(userId);
        var n = AddNotification(userId);

        _sender.Setup(s => s.SendAsync(invalidDevice, It.IsAny<PushMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PushDeliveryOutcome.InvalidSubscription);
        _sender.Setup(s => s.SendAsync(goodDevice, It.IsAny<PushMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PushDeliveryOutcome.Sent);

        var result = await Delivery().DeliverAsync(n.Id, CancellationToken.None);

        result.Should().Be(PushDeliveryStatus.Sent);
        invalidDevice.IsActive.Should().BeFalse();
        goodDevice.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task DeliverAsync_WhenAllDevicesFailOrThrow_MarksFailed()
    {
        var userId = Guid.NewGuid();
        var d1 = AddDevice(userId);
        var d2 = AddDevice(userId);
        var n = AddNotification(userId);

        _sender.Setup(s => s.SendAsync(d1, It.IsAny<PushMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));
        _sender.Setup(s => s.SendAsync(d2, It.IsAny<PushMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(PushDeliveryOutcome.TransientFailure);

        var result = await Delivery().DeliverAsync(n.Id, CancellationToken.None);

        result.Should().Be(PushDeliveryStatus.Failed);
    }

    [Fact]
    public async Task DeliverAsync_WhenCancelled_PropagatesOperationCanceled()
    {
        var userId = Guid.NewGuid();
        AddDevice(userId);
        var n = AddNotification(userId);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        _sender.Setup(s => s.SendAsync(It.IsAny<UserPushDevice>(), It.IsAny<PushMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        var act = () => Delivery().DeliverAsync(n.Id, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task SendNotificationHandler_PushScenarios_RespectOptOutPriorityAndQueueCapacity()
    {
        var pusher = new Mock<INotificationPusher>();
        var emailQueue = new Mock<INotificationEmailQueue>();
        var pushQueue = new Mock<INotificationPushQueue>();
        pushQueue.Setup(q => q.TryEnqueue(It.IsAny<Guid>())).Returns(true);

        var handler = new SendNotificationCommandHandler(
            _repo, _repo, pusher.Object, emailQueue.Object, TimeProvider.System, NullLogger<SendNotificationCommandHandler>.Instance, pushQueue.Object);

        var userOptOut = Guid.NewGuid();
        _repo.Preferences.Add(NotificationPreference.Create(userOptOut, true, DateTime.UtcNow, pushEnabled: false));

        // 1. Normal priority respects push opt-out
        var optOutRes = await handler.Handle(
            new SendNotificationCommand(userOptOut.ToString(), "Booking", "T", "B", null, null, "k1", false, SendPush: true, Priority: "Normal"),
            CancellationToken.None);
        _repo.Rows.Single(r => r.Id == optOutRes.NotificationId).PushStatus.Should().Be(PushDeliveryStatus.Disabled);
        pushQueue.Verify(q => q.TryEnqueue(optOutRes.NotificationId), Times.Never);

        // 2. High priority bypasses push opt-out
        var highRes = await handler.Handle(
            new SendNotificationCommand(userOptOut.ToString(), "Booking", "T", "B", null, null, "k2", false, SendPush: true, Priority: "High"),
            CancellationToken.None);
        var highRow = _repo.Rows.Single(r => r.Id == highRes.NotificationId);
        highRow.PushStatus.Should().Be(PushDeliveryStatus.Pending);
        highRow.Priority.Should().Be(NotificationPriority.High);
        pushQueue.Verify(q => q.TryEnqueue(highRes.NotificationId), Times.Once);

        // 3. Full push queue marks PushStatus Failed
        pushQueue.Setup(q => q.TryEnqueue(It.IsAny<Guid>())).Returns(false);
        var fullRes = await handler.Handle(
            new SendNotificationCommand(Guid.NewGuid().ToString(), "Session", "T", "B", null, null, "k3", false, SendPush: true),
            CancellationToken.None);
        _repo.Rows.Single(r => r.Id == fullRes.NotificationId).PushStatus.Should().Be(PushDeliveryStatus.Failed);
    }
}
