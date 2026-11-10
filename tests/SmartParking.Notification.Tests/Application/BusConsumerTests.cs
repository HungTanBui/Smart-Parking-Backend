using FluentAssertions;
using MassTransit;
using MediatR;
using Moq;
using SmartParking.Notification.Application.Features.Notifications.Commands.SendNotification;
using SmartParking.Notification.Infrastructure.Messaging;
using SmartParking.Shared.Contracts.Events.Booking;
using SmartParking.Shared.Contracts.Events.Notification;
using Xunit;

namespace SmartParking.Notification.Tests.Application;

/// <summary>
/// Bus requests take the same path as the gRPC Send call, and a refund produces one notification per payment.
/// </summary>
public class BusConsumerTests
{
    private readonly Mock<ISender> _sender = new();

    private static Mock<ConsumeContext<T>> Context<T>(T message) where T : class
    {
        var context = new Mock<ConsumeContext<T>>();
        context.SetupGet(c => c.Message).Returns(message);
        context.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        return context;
    }

    [Fact]
    public async Task SendNotificationRequested_RunsTheSendCommand_WithEveryField()
    {
        var userId = Guid.NewGuid();
        var request = new SendNotificationRequested(userId, "Booking", "Tiêu đề", "Nội dung", "/history", "ref-1", "reservation:1:confirmed", true);

        await new SendNotificationRequestedConsumer(_sender.Object).Consume(Context(request).Object);

        _sender.Verify(s => s.Send(
            new SendNotificationCommand(userId.ToString(), "Booking", "Tiêu đề", "Nội dung", "/history", "ref-1", "reservation:1:confirmed", true),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BookingRefunded_NotifiesThePayer_OncePerPayment()
    {
        var refund = new BookingRefundedEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 50_000m, DateTime.UtcNow);

        await new BookingRefundedConsumer(_sender.Object).Consume(Context(refund).Object);

        var command = BookingRefundedConsumer.ToCommand(refund);
        command.UserId.Should().Be(refund.UserId.ToString());
        command.Category.Should().Be("Payment");
        command.DedupKey.Should().Be($"refund:{refund.PaymentId}");
        command.Body.Should().Contain("50.000 đ");
        command.LinkUrl.Should().Be("/wallet");
        SendNotificationCommandValidator_Accepts(command);
        _sender.Verify(s => s.Send(command, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static void SendNotificationCommandValidator_Accepts(SendNotificationCommand command) =>
        new SendNotificationCommandValidator().Validate(command).IsValid.Should().BeTrue();
}
