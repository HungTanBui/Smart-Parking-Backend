using FluentAssertions;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Infrastructure.Notifications;
using SmartParking.Shared.Contracts.Events.Notification;
using Xunit;

namespace SmartParking.Parking.Tests.Sagas;

/// <summary>
/// Notifications go over the bus but keep the old contract: best effort, never throws, never hangs a request.
/// </summary>
public class NotificationBusSenderTests
{
    private readonly Mock<IBus> _bus = new();
    private static readonly NotificationMessage Message =
        new(Guid.NewGuid(), "Booking", "Đặt chỗ đã được xác nhận", "Nội dung", "/history", "ref", "reservation:1:confirmed", true);

    private NotificationBusSender Sender() => new(_bus.Object, NullLogger<NotificationBusSender>.Instance);

    [Fact]
    public async Task Publishes_TheSameFields()
    {
        await Sender().SendAsync(Message, CancellationToken.None);

        _bus.Verify(b => b.Publish(
            new SendNotificationRequested(Message.UserId, Message.Category, Message.Title, Message.Body, Message.LinkUrl, Message.ReferenceId, Message.DedupKey, Message.SendEmail),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BrokerDown_IsSwallowed()
    {
        _bus.Setup(b => b.Publish(It.IsAny<SendNotificationRequested>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("broker unreachable"));

        var act = () => Sender().SendAsync(Message, CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task HangingBroker_GivesUpAfterTheTimeout()
    {
        _bus.Setup(b => b.Publish(It.IsAny<SendNotificationRequested>(), It.IsAny<CancellationToken>()))
            .Returns<SendNotificationRequested, CancellationToken>((_, ct) => Task.Delay(Timeout.Infinite, ct));

        var started = DateTime.UtcNow;
        await Sender().SendAsync(Message, CancellationToken.None);

        (DateTime.UtcNow - started).Should().BeLessThan(NotificationBusSender.SendTimeout + TimeSpan.FromSeconds(2));
    }
}
