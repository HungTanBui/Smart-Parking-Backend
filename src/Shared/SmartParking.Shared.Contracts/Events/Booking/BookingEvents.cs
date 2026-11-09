namespace SmartParking.Shared.Contracts.Events.Booking;

// Integration contracts for the booking <-> payment saga (ADR-001). Records are immutable; add fields, never rename or remove.

/// <summary>Parking created a reservation that holds a slot until <paramref name="HoldExpiresAt"/> while it waits for payment.</summary>
public record ReservationCreatedEvent(Guid ReservationId, Guid UserId, decimal TotalAmount, DateTime HoldExpiresAt);

/// <summary>Parking confirmed a reservation (paid, slot kept).</summary>
public record ReservationConfirmedEvent(Guid ReservationId, Guid UserId);

/// <summary>Parking cancelled a reservation that was still waiting for payment.</summary>
public record ReservationCancelledEvent(Guid ReservationId, Guid UserId);

/// <summary>Parking expired a reservation whose payment hold ran out.</summary>
public record ReservationExpiredEvent(Guid ReservationId, Guid UserId);

/// <summary>Payment completed a booking payment (gateway or wallet) for <paramref name="ReservationId"/>.</summary>
public record BookingPaymentSucceededEvent(Guid ReservationId, Guid PaymentId, Guid UserId, decimal Amount, string PaymentMethod, DateTime PaidAtUtc);

/// <summary>Saga command: confirm a reservation because this payment covers it.</summary>
public record ConfirmPaidReservation(Guid ReservationId, Guid PaymentId, decimal Amount);

/// <summary>Parking could not confirm the reservation for this payment (cancelled, slot taken, wrong amount…).</summary>
public record ReservationPaymentRejectedEvent(Guid ReservationId, Guid PaymentId, string Reason);

/// <summary>Saga command: return this payment to the user's wallet.</summary>
public record BookingRefundRequested(Guid ReservationId, Guid PaymentId, Guid UserId, decimal Amount, string Reason);

/// <summary>Payment credited the refund to the user's wallet.</summary>
public record BookingRefundedEvent(Guid ReservationId, Guid PaymentId, Guid UserId, decimal Amount, DateTime RefundedAtUtc);
