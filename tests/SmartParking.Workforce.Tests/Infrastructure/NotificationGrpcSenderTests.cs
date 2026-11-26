using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Shared.Grpc.Notification;
using SmartParking.Workforce.Application.Interfaces;
using SmartParking.Workforce.Infrastructure.Notifications;

namespace SmartParking.Workforce.Tests.Infrastructure;

public class NotificationGrpcSenderTests
{
    /// <summary>Checks request mapping and optional fields are passed to Notification Service.</summary>
    /// <param name="optional">Whether optional fields have values.</param>
    /// <returns>The sender assertion task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SendAsync_Notification_MapsRequestAndCallerToken(bool optional)
    {
        using var cts = new CancellationTokenSource(); var user = Guid.NewGuid();
        var message = new NotificationMessage(user, "Shift", "title", "body", optional ? "/shifts" : null, optional ? "ref" : null, "dedup", true);
        var client = new Mock<NotificationGrpc.NotificationGrpcClient>();
        client.Setup(c => c.SendAsync(It.Is<SendNotificationRequest>(r => r.UserId == user.ToString() && r.Category == "Shift" && r.Title == "title" && r.Body == "body" && r.LinkUrl == (message.LinkUrl ?? "") && r.ReferenceId == (message.ReferenceId ?? "") && r.DedupKey == "dedup" && r.SendEmail), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), cts.Token))
            .Returns(new AsyncUnaryCall<SendNotificationResponse>(Task.FromResult(new SendNotificationResponse()), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { }));
        await new NotificationGrpcSender(client.Object, NullLogger<NotificationGrpcSender>.Instance).SendAsync(message, cts.Token);
        client.VerifyAll();
    }

    /// <summary>Checks notification delivery errors are logged and do not fail workforce operations.</summary>
    /// <returns>The sender assertion task.</returns>
    [Fact]
    public async Task SendAsync_DependencyUnavailable_LogsFailureAndCompletes()
    {
        var client = new Mock<NotificationGrpc.NotificationGrpcClient>(); var logger = new Mock<ILogger<NotificationGrpcSender>>();
        client.Setup(c => c.SendAsync(It.IsAny<SendNotificationRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>())).Throws(new RpcException(new Status(StatusCode.Unavailable, "down")));
        await new NotificationGrpcSender(client.Object, logger.Object).SendAsync(new(Guid.NewGuid(), "Shift", "title", "body", null, null, "dedup", false), default);
        logger.Verify(l => l.Log(LogLevel.Warning, It.IsAny<EventId>(), It.Is<It.IsAnyType>((state, _) => state.ToString()!.Contains("dedup")), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}
