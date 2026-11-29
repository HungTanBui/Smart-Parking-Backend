using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Session.Tests.Infrastructure;

/// <summary>
/// Unit tests for <see cref="NotificationGrpcSender"/> mapping <see cref="NotificationMessage.SendPush"/> and <see cref="NotificationMessage.Priority"/>.
/// </summary>
public class NotificationGrpcSenderTests
{
    private static AsyncUnaryCall<SendNotificationResponse> UnarySuccess(SendNotificationResponse response) =>
        new(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { });

    /// <summary>
    /// Verifies <see cref="NotificationGrpcSender.SendAsync"/> maps <c>SendPush</c> and <c>Priority</c> onto the gRPC request.
    /// </summary>
    [Fact]
    public async Task SendAsync_MapsSendPushAndPriorityAndNullableFields()
    {
        var mockClient = new Mock<NotificationGrpc.NotificationGrpcClient>();
        SendNotificationRequest? captured = null;

        mockClient.Setup(c => c.SendAsync(
                It.IsAny<SendNotificationRequest>(),
                It.IsAny<Metadata?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<SendNotificationRequest, Metadata?, DateTime?, CancellationToken>((req, _, _, _) => captured = req)
            .Returns(UnarySuccess(new SendNotificationResponse { Created = true, NotificationId = "n-1" }));

        var sender = new NotificationGrpcSender(mockClient.Object, NullLogger<NotificationGrpcSender>.Instance);
        var userId = Guid.NewGuid();

        await sender.SendAsync(
            new NotificationMessage(
                userId,
                "Session",
                "Title",
                "Body",
                null,
                null,
                "dedup-1",
                SendEmail: true,
                SendPush: true,
                Priority: "High"),
            CancellationToken.None);

        captured.Should().NotBeNull();
        captured!.UserId.Should().Be(userId.ToString());
        captured.SendEmail.Should().BeTrue();
        captured.SendPush.Should().BeTrue();
        captured.Priority.Should().Be("High");
        captured.LinkUrl.Should().BeEmpty();
        captured.ReferenceId.Should().BeEmpty();
    }

    /// <summary>
    /// Verifies blank priority falls back to <c>Normal</c> on the gRPC request.
    /// </summary>
    [Fact]
    public async Task SendAsync_BlankPriority_DefaultsToNormal()
    {
        var mockClient = new Mock<NotificationGrpc.NotificationGrpcClient>();
        SendNotificationRequest? captured = null;

        mockClient.Setup(c => c.SendAsync(
                It.IsAny<SendNotificationRequest>(),
                It.IsAny<Metadata?>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<SendNotificationRequest, Metadata?, DateTime?, CancellationToken>((req, _, _, _) => captured = req)
            .Returns(UnarySuccess(new SendNotificationResponse { Created = true, NotificationId = "n-2" }));

        var sender = new NotificationGrpcSender(mockClient.Object, NullLogger<NotificationGrpcSender>.Instance);

        await sender.SendAsync(
            new NotificationMessage(
                Guid.NewGuid(),
                "Session",
                "Title",
                "Body",
                "/sessions",
                "ref-2",
                "dedup-2",
                SendEmail: false,
                SendPush: false,
                Priority: ""),
            CancellationToken.None);

        captured.Should().NotBeNull();
        captured!.SendPush.Should().BeFalse();
        captured.Priority.Should().Be("Normal");
        captured.LinkUrl.Should().Be("/sessions");
        captured.ReferenceId.Should().Be("ref-2");
    }
}
