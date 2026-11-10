using MassTransit;

namespace SmartParking.Parking.Infrastructure.Persistence.Sagas;

/// <summary>
/// Saga state of one reservation's payment (ADR-001). One row per reservation, keyed by the reservation id.
/// Lives in Persistence so <c>ParkingDbContext</c> can map it without referencing the state machine.
/// </summary>
public class BookingPaymentState : SagaStateMachineInstance
{
    /// <summary>Stored name of the state in which the payment is being refunded (matches the state machine's property name).</summary>
    public const string RefundPendingState = "RefundPending";

    /// <summary>Stored name of the state after the refund reached the wallet.</summary>
    public const string RefundedState = "Refunded";

    /// <summary>The reservation id.</summary>
    public Guid CorrelationId { get; set; }

    /// <summary>Name of the current state (AwaitingPayment, Confirming, Confirmed, Cancelled, Expired, RefundPending, Refunded).</summary>
    public string CurrentState { get; set; } = string.Empty;

    /// <summary>Owner of the reservation, from <c>ReservationCreatedEvent</c>; null until that event arrives.</summary>
    public Guid? OwnerUserId { get; set; }

    /// <summary>Price of the reservation in VND, from <c>ReservationCreatedEvent</c>.</summary>
    public decimal? TotalAmount { get; set; }

    /// <summary>The first payment received for this reservation. Any other payment is refunded.</summary>
    public Guid? PaymentId { get; set; }

    /// <summary>Who made <see cref="PaymentId"/>; the refund goes to this user's wallet.</summary>
    public Guid? PayerUserId { get; set; }

    /// <summary>Amount of <see cref="PaymentId"/> in VND.</summary>
    public decimal? PaidAmount { get; set; }

    /// <summary>Last time the saga changed (UTC).</summary>
    public DateTime UpdatedAtUtc { get; set; }

    /// <summary>Optimistic concurrency token (SQL Server rowversion).</summary>
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
