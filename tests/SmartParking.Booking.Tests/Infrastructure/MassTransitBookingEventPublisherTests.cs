using FluentAssertions;
using MassTransit;
using Moq;
using SmartParking.Booking.Infrastructure.Messaging;
using SmartParking.Shared.Contracts.Events.Booking;

namespace SmartParking.Booking.Tests.Infrastructure;

/// <summary>
/// Tests for <see cref="MassTransitBookingEventPublisher"/>.
/// </summary>
public class MassTransitBookingEventPublisherTests
{
    /// <summary>
    /// Verifies <see cref="MassTransitBookingEventPublisher.RequestRefundAsync"/> publishes <see cref="ReservationRefundRequestedEvent"/>.
    /// </summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task MassTransitBookingEventPublisher_RequestRefundAsync_PublishesEvent()
    {
        var publishEndpoint = new Mock<IPublishEndpoint>();
        var publisher = new MassTransitBookingEventPublisher(publishEndpoint.Object);
        var resId = Guid.NewGuid();

        await publisher.RequestRefundAsync(resId, 75, "User cancelled", CancellationToken.None);

        publishEndpoint.Verify(
            p => p.Publish(
                It.Is<ReservationRefundRequestedEvent>(e =>
                    e.ReservationId == resId && e.RefundPercent == 75 && e.Reason == "User cancelled"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
