using MassTransit;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Infrastructure.Persistence.Sagas;
using SmartParking.Shared.Contracts.Events.Booking;

namespace SmartParking.Parking.Infrastructure.Sagas;

/// <summary>
/// Booking payment saga (ADR-001): makes sure every payment for a reservation ends either in a confirmed booking
/// or in a refund to the payer's wallet, whatever order the events arrive in.
/// The first payment seen is the "primary" one; any other payment for the same reservation is refunded at once.
/// Pairs of state and event not listed below are ignored (logged), so a late or repeated event never faults.
/// </summary>
public class BookingPaymentStateMachine : MassTransitStateMachine<BookingPaymentState>
{
    public State AwaitingPayment { get; private set; } = null!;
    public State Confirming { get; private set; } = null!;
    public State Confirmed { get; private set; } = null!;
    public State Cancelled { get; private set; } = null!;
    public State Expired { get; private set; } = null!;
    public State RefundPending { get; private set; } = null!;
    public State Refunded { get; private set; } = null!;

    public Event<ReservationCreatedEvent> ReservationCreated { get; private set; } = null!;
    public Event<ReservationConfirmedEvent> ReservationConfirmed { get; private set; } = null!;
    public Event<ReservationCancelledEvent> ReservationCancelled { get; private set; } = null!;
    public Event<ReservationExpiredEvent> ReservationExpired { get; private set; } = null!;
    public Event<BookingPaymentSucceededEvent> PaymentSucceeded { get; private set; } = null!;
    public Event<ReservationPaymentRejectedEvent> PaymentRejected { get; private set; } = null!;
    public Event<Fault<ConfirmPaidReservation>> ConfirmFaulted { get; private set; } = null!;
    public Event<BookingRefundedEvent> RefundCompleted { get; private set; } = null!;

    /// <summary>Builds the state machine.</summary>
    /// <param name="logger">Logger for ignored events.</param>
    public BookingPaymentStateMachine(ILogger<BookingPaymentStateMachine> logger)
    {
        InstanceState(x => x.CurrentState);

        // Events that may arrive first create the saga; the others are dropped when no saga exists.
        Event(() => ReservationCreated, e => e.CorrelateById(m => m.Message.ReservationId));
        Event(() => ReservationConfirmed, e => e.CorrelateById(m => m.Message.ReservationId));
        Event(() => PaymentSucceeded, e => e.CorrelateById(m => m.Message.ReservationId));
        Event(() => ReservationCancelled, e => { e.CorrelateById(m => m.Message.ReservationId); e.OnMissingInstance(m => m.Discard()); });
        Event(() => ReservationExpired, e => { e.CorrelateById(m => m.Message.ReservationId); e.OnMissingInstance(m => m.Discard()); });
        Event(() => PaymentRejected, e => { e.CorrelateById(m => m.Message.ReservationId); e.OnMissingInstance(m => m.Discard()); });
        Event(() => ConfirmFaulted, e => { e.CorrelateById(m => m.Message.Message.ReservationId); e.OnMissingInstance(m => m.Discard()); });
        Event(() => RefundCompleted, e => { e.CorrelateById(m => m.Message.ReservationId); e.OnMissingInstance(m => m.Discard()); });

        OnUnhandledEvent(context =>
        {
            logger.LogInformation("Booking saga {ReservationId} in {State} ignored {Event}",
                context.Saga.CorrelationId, context.Saga.CurrentState, context.Event.Name);
            return context.Ignore();
        });

        Initially(
            When(ReservationCreated)
                .Then(c => RememberReservation(c.Saga, c.Message))
                .TransitionTo(AwaitingPayment),
            When(PaymentSucceeded)
                .Then(c => RememberPrimaryPayment(c.Saga, c.Message))
                .Publish(c => ConfirmCommand(c.Message))
                .TransitionTo(Confirming),
            When(ReservationConfirmed)
                .Then(c => Touch(c.Saga))
                .TransitionTo(Confirmed));

        // ReservationCreated can arrive after the payment (separate outboxes): only fill what is missing.
        // PaymentSucceeded is also handled by the During blocks below; the filters are mutually exclusive
        // (here: a primary payment exists and this one differs; below: no primary payment yet). Keep it that way.
        DuringAny(
            When(ReservationCreated)
                .Then(c => RememberReservation(c.Saga, c.Message)),
            When(PaymentSucceeded, c => IsOtherPayment(c.Saga, c.Message))
                .Publish(c => RefundCommand(c.Message, "DUPLICATE_PAYMENT"))
                .Then(c => Touch(c.Saga)));

        During(AwaitingPayment,
            When(PaymentSucceeded, c => c.Saga.PaymentId == null)
                .Then(c => RememberPrimaryPayment(c.Saga, c.Message))
                .Publish(c => ConfirmCommand(c.Message))
                .TransitionTo(Confirming),
            When(ReservationConfirmed).Then(c => Touch(c.Saga)).TransitionTo(Confirmed),
            When(ReservationCancelled).Then(c => Touch(c.Saga)).TransitionTo(Cancelled),
            When(ReservationExpired).Then(c => Touch(c.Saga)).TransitionTo(Expired));

        // While Parking decides, Expired / Cancelled are ignored: the consumer answers Confirmed or Rejected.
        During(Confirming,
            When(ReservationConfirmed).Then(c => Touch(c.Saga)).TransitionTo(Confirmed),
            When(PaymentRejected, c => c.Message.PaymentId == c.Saga.PaymentId)
                .Publish(c => PrimaryRefund(c.Saga, c.Message.Reason))
                .Then(c => Touch(c.Saga))
                .TransitionTo(RefundPending),
            When(ConfirmFaulted, c => c.Message.Message.PaymentId == c.Saga.PaymentId)
                .Publish(c => PrimaryRefund(c.Saga, "CONFIRM_FAILED"))
                .Then(c => Touch(c.Saga))
                .TransitionTo(RefundPending));

        // A payment for a reservation that expired or was cancelled: Parking confirms it late or rejects it.
        During(Expired, Cancelled,
            When(PaymentSucceeded, c => c.Saga.PaymentId == null)
                .Then(c => RememberPrimaryPayment(c.Saga, c.Message))
                .Publish(c => ConfirmCommand(c.Message))
                .TransitionTo(Confirming));

        During(Expired,
            When(ReservationConfirmed).Then(c => Touch(c.Saga)).TransitionTo(Confirmed));

        // Wallet payments confirm over gRPC right after paying, so Confirmed often comes before the payment event:
        // the first payment then is the one that paid for the booking, not a second one.
        During(Confirmed,
            When(PaymentSucceeded, c => c.Saga.PaymentId == null)
                .Then(c => RememberPrimaryPayment(c.Saga, c.Message)));

        During(RefundPending,
            When(RefundCompleted, c => c.Message.PaymentId == c.Saga.PaymentId)
                .Then(c => Touch(c.Saga))
                .TransitionTo(Refunded));
    }

    /// <summary>True when the saga already has a primary payment and this one is a different payment.</summary>
    /// <param name="saga">The saga.</param>
    /// <param name="message">The payment event.</param>
    /// <returns>Whether the payment must be refunded as a duplicate.</returns>
    public static bool IsOtherPayment(BookingPaymentState saga, BookingPaymentSucceededEvent message) =>
        saga.PaymentId != null && saga.PaymentId != message.PaymentId;

    private static void RememberReservation(BookingPaymentState saga, ReservationCreatedEvent message)
    {
        saga.OwnerUserId ??= message.UserId;
        saga.TotalAmount ??= message.TotalAmount;
        Touch(saga);
    }

    private static void RememberPrimaryPayment(BookingPaymentState saga, BookingPaymentSucceededEvent message)
    {
        saga.PaymentId = message.PaymentId;
        saga.PayerUserId = message.UserId;
        saga.PaidAmount = message.Amount;
        Touch(saga);
    }

    private static void Touch(BookingPaymentState saga) => saga.UpdatedAtUtc = DateTime.UtcNow;

    private static ConfirmPaidReservation ConfirmCommand(BookingPaymentSucceededEvent message) =>
        new(message.ReservationId, message.PaymentId, message.Amount);

    private static BookingRefundRequested RefundCommand(BookingPaymentSucceededEvent message, string reason) =>
        new(message.ReservationId, message.PaymentId, message.UserId, message.Amount, reason);

    private static BookingRefundRequested PrimaryRefund(BookingPaymentState saga, string reason) =>
        new(saga.CorrelationId, saga.PaymentId!.Value, saga.PayerUserId ?? Guid.Empty, saga.PaidAmount ?? 0m, reason);
}
