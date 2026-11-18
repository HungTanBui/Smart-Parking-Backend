namespace SmartParking.Booking.Application.Interfaces;

/// <summary>
/// Integration events Booking sends to other services. With the EF outbox the message is stored by the
/// next SaveChanges, so callers publish before saving.
/// </summary>
public interface IBookingEventPublisher
{
    /// <summary>
    /// Asks Payment to settle the money held for a reservation Booking will not honour.
    /// Payment refunds each completed deposit once, whichever path asks first.
    /// </summary>
    /// <param name="reservationId">Reservation the deposits reference.</param>
    /// <param name="refundPercent">Share of each deposit to return (0-100).</param>
    /// <param name="reason">Reason shown on the wallet transaction.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task RequestRefundAsync(Guid reservationId, int refundPercent, string reason, CancellationToken cancellationToken = default);
}
