using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Application.DTOs;
using SmartParking.Notification.Application.Features.Notifications.Commands.SendNotification;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;

namespace SmartParking.Notification.Tests.Application;

/// <summary>
/// Tests for <see cref="SendNotificationCommandHandler"/>: dedupe, user id normalisation, email choice, push isolation.
/// </summary>
public class SendNotificationHandlerTests
{
    private readonly FakeNotificationRepository _repo = new();
    private readonly Mock<INotificationPusher> _pusher = new();
    private readonly Mock<INotificationEmailQueue> _queue = new();

    public SendNotificationHandlerTests() => _queue.Setup(q => q.TryEnqueue(It.IsAny<Guid>())).Returns(true);

    private SendNotificationCommandHandler Handler() =>
        new(_repo, _repo, _pusher.Object, _queue.Object, TimeProvider.System, NullLogger<SendNotificationCommandHandler>.Instance);

    private static SendNotificationCommand Command(string userId, string dedupKey = "reservation:1:confirmed", bool sendEmail = true) =>
        new(userId, "Booking", "Đặt chỗ đã xác nhận", "Ô A-01", "/reservations/1", "1", dedupKey, sendEmail);

    [Fact]
    public async Task Handle_FirstTime_ShouldStorePushAndQueueEmail()
    {
        // Arrange
        var userId = Guid.NewGuid();

        // Act
        var result = await Handler().Handle(Command(userId.ToString()), CancellationToken.None);

        // Assert
        result.Created.Should().BeTrue();
        _repo.Rows.Should().ContainSingle().Which.EmailStatus.Should().Be(EmailDeliveryStatus.Pending);
        _pusher.Verify(p => p.PushAsync(userId.ToString(), It.Is<NotificationDto>(d => d.Id == result.NotificationId), It.IsAny<CancellationToken>()), Times.Once);
        _queue.Verify(q => q.TryEnqueue(result.NotificationId), Times.Once);
    }

    [Fact]
    public async Task Handle_SentTwiceWithSameDedupKey_ShouldStoreAndPushOnce()
    {
        // Arrange
        var userId = Guid.NewGuid().ToString();

        // Act
        var first = await Handler().Handle(Command(userId), CancellationToken.None);
        var second = await Handler().Handle(Command(userId), CancellationToken.None);

        // Assert
        _repo.Rows.Should().HaveCount(1);
        second.Created.Should().BeFalse();
        second.NotificationId.Should().Be(first.NotificationId);
        _pusher.Verify(p => p.PushAsync(It.IsAny<string>(), It.IsAny<NotificationDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_SameDedupKeyForDifferentUsers_ShouldStoreBoth()
    {
        // Act
        await Handler().Handle(Command(Guid.NewGuid().ToString()), CancellationToken.None);
        await Handler().Handle(Command(Guid.NewGuid().ToString()), CancellationToken.None);

        // Assert
        _repo.Rows.Should().HaveCount(2);
    }

    [Fact]
    public async Task Handle_UserIdInUpperCaseWithBraces_ShouldPushToJwtFormUserId()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var raw = "{" + userId.ToString().ToUpperInvariant() + "}";

        // Act
        await Handler().Handle(Command(raw), CancellationToken.None);

        // Assert
        _pusher.Verify(p => p.PushAsync(userId.ToString("D"), It.IsAny<NotificationDto>(), It.IsAny<CancellationToken>()), Times.Once);
        _repo.Rows.Single().UserId.Should().Be(userId);
    }

    [Fact]
    public async Task Handle_WhenUserTurnedEmailOff_ShouldMarkEmailDisabled()
    {
        // Arrange
        var userId = Guid.NewGuid();
        _repo.Preferences.Add(NotificationPreference.Create(userId, emailEnabled: false, DateTime.UtcNow));

        // Act
        await Handler().Handle(Command(userId.ToString()), CancellationToken.None);

        // Assert
        _repo.Rows.Single().EmailStatus.Should().Be(EmailDeliveryStatus.Disabled);
        _queue.Verify(q => q.TryEnqueue(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenEmailNotRequested_ShouldNotQueue()
    {
        // Act
        await Handler().Handle(Command(Guid.NewGuid().ToString(), sendEmail: false), CancellationToken.None);

        // Assert
        _repo.Rows.Single().EmailStatus.Should().Be(EmailDeliveryStatus.NotRequested);
        _queue.Verify(q => q.TryEnqueue(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenPushThrows_ShouldStillReturnCreated()
    {
        // Arrange
        _pusher.Setup(p => p.PushAsync(It.IsAny<string>(), It.IsAny<NotificationDto>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("hub down"));

        // Act
        var result = await Handler().Handle(Command(Guid.NewGuid().ToString()), CancellationToken.None);

        // Assert
        result.Created.Should().BeTrue();
        _repo.Rows.Should().HaveCount(1);
    }

    [Fact]
    public async Task Handle_WhenEmailQueueFull_ShouldMarkEmailFailed()
    {
        // Arrange
        _queue.Setup(q => q.TryEnqueue(It.IsAny<Guid>())).Returns(false);

        // Act
        await Handler().Handle(Command(Guid.NewGuid().ToString()), CancellationToken.None);

        // Assert
        _repo.Rows.Single().EmailStatus.Should().Be(EmailDeliveryStatus.Failed);
    }

    [Fact]
    public async Task Handle_WhenInsertLosesRace_ShouldReturnExistingWithoutPush()
    {
        // Arrange: the dedup lookup misses, then the unique index rejects the insert.
        var userId = Guid.NewGuid();
        var winner = UserNotification.Create(userId, NotificationCategory.Booking, "t", "b", null, null, "k", EmailDeliveryStatus.NotRequested, DateTime.UtcNow);
        var repo = new Mock<FakeNotificationRepository> { CallBase = true };
        repo.SetupSequence(r => r.GetByDedupKeyAsync(userId, "k", It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserNotification?)null)
            .ReturnsAsync(winner);
        repo.Setup(r => r.TryInsertAsync(It.IsAny<UserNotification>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var handler = new SendNotificationCommandHandler(repo.Object, repo.Object, _pusher.Object, _queue.Object, TimeProvider.System,
            NullLogger<SendNotificationCommandHandler>.Instance);

        // Act
        var result = await handler.Handle(Command(userId.ToString(), dedupKey: "k"), CancellationToken.None);

        // Assert
        result.Should().Be(new SendNotificationResult(winner.Id, false));
        _pusher.Verify(p => p.PushAsync(It.IsAny<string>(), It.IsAny<NotificationDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
