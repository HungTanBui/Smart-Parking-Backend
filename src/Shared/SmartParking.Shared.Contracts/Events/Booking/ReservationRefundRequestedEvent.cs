namespace SmartParking.Shared.Contracts.Events.Booking;

/// <summary>
/// Booking asks Payment to settle the money held for a reservation it will not honour
/// (cancelled, expired, or paid twice). Payment decides which completed deposits to refund.
/// </summary>
/// <param name="ReservationId">Reservation the deposits reference (PaymentTransaction.OrderReferenceId).</param>
/// <param name="RefundPercent">Share of each refundable deposit to return to the wallet (0-100).</param>
/// <param name="Reason">Short reason shown in the wallet transaction description.</param>
public sealed record ReservationRefundRequestedEvent(
    Guid ReservationId,
    int RefundPercent,
    string Reason);
