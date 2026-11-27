using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Infrastructure.Notifications;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Parking.Tests.Infrastructure;

/// <summary>
/// Tests for <see cref="NotificationGrpcSender"/>.
/// </summary>
public class NotificationGrpcSenderTests
{
    /// <summary>
    /// Verifies <see cref="NotificationGrpcSender"/> sends notifications over gRPC and swallows delivery errors.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task NotificationGrpcSender_SendsSuccessfully_AndSwallowsExceptions()
    {
        var clientMock = new Mock<NotificationGrpc.NotificationGrpcClient>();
        clientMock
            .Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(new AsyncUnaryCall<SendNotificationResponse>(
                Task.FromResult(new SendNotificationResponse()),
                Task.FromResult(new Metadata()),
                () => Status.DefaultSuccess,
                () => new Metadata(),
                () => { }));

        var sender = new NotificationGrpcSender(clientMock.Object, NullLogger<NotificationGrpcSender>.Instance);
        var message = new NotificationMessage(Guid.NewGuid(), "Booking", "Title", "Body", null, null, "dedup-1", false);

        await sender.SendAsync(message, CancellationToken.None);
        clientMock.Verify(
            c => c.SendAsync(It.IsAny<SendNotificationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()),
            Times.Once);

        clientMock
            .Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "down")));

        var act = () => sender.SendAsync(message, CancellationToken.None);
        await act.Should().NotThrowAsync();
    }
}
