using System.Diagnostics;
using Grpc.Net.Client;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Infrastructure.Notifications;
using SmartParking.Shared.Grpc.Notification;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// A Notification Service outage must never fail or stall a booking.
/// </summary>
public class NotificationGrpcSenderTests
{
    [Fact]
    public async Task SendAsync_WhenNotificationServiceIsDown_ShouldNotThrowAndReturnWithinDeadline()
    {
        // Arrange: nothing listens on port 1.
        using var channel = GrpcChannel.ForAddress("http://127.0.0.1:1");
        var sender = new NotificationGrpcSender(new NotificationGrpc.NotificationGrpcClient(channel), NullLogger<NotificationGrpcSender>.Instance);
        var message = new NotificationMessage(Guid.NewGuid(), "Booking", "t", "b", "/history", null, "reservation:x:created", false);
        var watch = Stopwatch.StartNew();

        // Act
        var act = () => sender.SendAsync(message, CancellationToken.None);

        // Assert
        await act.Should().NotThrowAsync();
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }
}
