using MassTransit;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Shared.Contracts.Events.Booking;

namespace SmartParking.Booking.Infrastructure.Messaging;

/// <inheritdoc />
public sealed class MassTransitBookingEventPublisher(IPublishEndpoint publishEndpoint) : IBookingEventPublisher
{
    /// <inheritdoc />
    public Task RequestRefundAsync(Guid reservationId, int refundPercent, string reason, CancellationToken cancellationToken = default)
        => publishEndpoint.Publish(new ReservationRefundRequestedEvent(reservationId, refundPercent, reason), cancellationToken);
}
