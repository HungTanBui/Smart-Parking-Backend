using MassTransit;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.Features.Reservations;
using SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Shared.Contracts.Events.Booking;
using SmartParking.Parking.Application.Features.Reservations.Queries.GetSlotAvailability;
using SmartParking.Parking.Infrastructure.Notifications;

namespace SmartParking.Parking.Infrastructure.Sagas;

/// <summary>
/// Confirms a reservation that a payment covers, on behalf of the booking saga, or tells the saga it cannot
/// (so the payment is refunded). The only place where a payment that arrived after the hold expired can confirm.
/// Runs inside the endpoint's EF outbox: everything it publishes leaves only if its changes commit.
/// </summary>
public class ConfirmPaidReservationConsumer : IConsumer<ConfirmPaidReservation>
{
    /// <summary>Reasons sent in <see cref="ReservationPaymentRejectedEvent"/>.</summary>
    public static class Reasons
    {
        public const string NotFound = "RESERVATION_NOT_FOUND";
        public const string NotPayable = "RESERVATION_NOT_PAYABLE";
        public const string AmountMismatch = "PAYMENT_AMOUNT_MISMATCH";
        public const string SlotUnavailable = "SLOT_UNAVAILABLE";
    }

    /// <summary>Same key as the hold-slot command, so a late confirmation and a new hold never race for one slot.</summary>
    public static string SlotLockKey(Guid slotId) => $"lock:slot:{slotId}";

    private readonly IReservationRepository _reservations;
    private readonly IParkingSlotRepository _slots;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDistributedLockService _locks;
    private readonly ILogger<ConfirmPaidReservationConsumer> _logger;

    /// <summary>Creates the consumer.</summary>
    /// <param name="reservations">Reservation repository.</param>
    /// <param name="slots">Slot repository.</param>
    /// <param name="unitOfWork">Unit of work (publishes the reservation events through the outbox).</param>
    /// <param name="locks">Distributed lock service.</param>
    /// <param name="logger">Logger.</param>
    public ConfirmPaidReservationConsumer(
        IReservationRepository reservations,
        IParkingSlotRepository slots,
        IUnitOfWork unitOfWork,
        IDistributedLockService locks,
        ILogger<ConfirmPaidReservationConsumer> logger)
    {
        _reservations = reservations;
        _slots = slots;
        _unitOfWork = unitOfWork;
        _locks = locks;
        _logger = logger;
    }

    /// <summary>
    /// Confirms the reservation, re-announces an existing confirmation, or rejects the payment.
    /// No user check: the command only comes from the saga, never from a client.
    /// </summary>
    /// <param name="context">The consume context.</param>
    /// <exception cref="InvalidOperationException">The slot lock is held by another request; the message is retried.</exception>
    public async Task Consume(ConsumeContext<ConfirmPaidReservation> context)
    {
        var message = context.Message;
        var ct = context.CancellationToken;

        var reservation = await _reservations.GetByIdAsync(message.ReservationId, ct);
        if (reservation == null)
        {
            await Reject(context, Reasons.NotFound);
            return;
        }

        if (reservation.Status == ReservationStatus.Confirmed)
        {
            // Already confirmed (gRPC confirm after a wallet payment, or a redelivered command): tell the saga again.
            await context.Publish(new ReservationConfirmedEvent(reservation.Id, reservation.UserId), ct);
            return;
        }

        if (reservation.Status is not (ReservationStatus.Pending or ReservationStatus.Expired))
        {
            await Reject(context, Reasons.NotPayable);
            return;
        }

        await using var slotLock = await _locks.TryAcquireLockAsync(SlotLockKey(reservation.SlotId), TimeSpan.FromSeconds(10))
            ?? throw new InvalidOperationException($"Slot {reservation.SlotId} is locked by another request; retrying.");

        if (message.Amount != reservation.TotalAmount)
        {
            _logger.LogWarning("Payment {PaymentId} of {Paid} VND does not match reservation {ReservationId} ({Total} VND)",
                message.PaymentId, message.Amount, reservation.Id, reservation.TotalAmount);
            await RejectAndClose(context, reservation, Reasons.AmountMismatch);
            return;
        }

        var confirmed = reservation.Status == ReservationStatus.Expired
            ? await PaymentCheck.TryConfirmLatePaymentAsync(reservation, _reservations, _slots, ct)
            : await PaymentCheck.TryConfirmAsync(reservation, _reservations, _slots, ct);

        if (!confirmed)
        {
            _logger.LogWarning("Reservation {ReservationId} cannot be honoured for payment {PaymentId}; refunding", reservation.Id, message.PaymentId);
            await RejectAndClose(context, reservation, Reasons.SlotUnavailable);
            return;
        }

        await context.Publish(NotificationRequests.From(ReservationNotifications.Confirmed(reservation)), ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Rejects the payment and closes a still-pending reservation in the same commit, giving back the slot it holds:
    /// the payment is being refunded, so neither the expiry worker nor the REST confirm may later find the reservation
    /// "paid in full" and confirm it, and the slot must not stay reserved by a dead hold.
    /// </summary>
    private async Task RejectAndClose(ConsumeContext<ConfirmPaidReservation> context, Reservation reservation, string reason)
    {
        var ct = context.CancellationToken;
        if (reservation.Status == ReservationStatus.Pending)
        {
            reservation.MarkAsExpired();
            _reservations.Update(reservation);

            var slot = await _slots.GetByIdAsync(reservation.SlotId, ct);
            if (slot != null && SlotAvailability.IsHeldBy(slot, reservation))
            {
                slot.MarkAsAvailable();
                await _slots.UpdateAsync(slot, ct);
            }
        }

        await Reject(context, reason);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    private Task Reject(ConsumeContext<ConfirmPaidReservation> context, string reason)
    {
        _logger.LogInformation("Payment {PaymentId} rejected for reservation {ReservationId}: {Reason}",
            context.Message.PaymentId, context.Message.ReservationId, reason);
        return context.Publish(new ReservationPaymentRejectedEvent(context.Message.ReservationId, context.Message.PaymentId, reason),
            context.CancellationToken);
    }
}

/// <summary>
/// Gives the consumer a fixed endpoint name so its retry policy can be placed outside the EF outbox
/// (see <c>DependencyInjection.AddParkingInfrastructure</c>).
/// </summary>
public class ConfirmPaidReservationConsumerDefinition : ConsumerDefinition<ConfirmPaidReservationConsumer>
{
    /// <summary>Queue name of the consumer.</summary>
    public const string QueueName = "confirm-paid-reservation";

    /// <summary>
    /// Retry intervals before the command faults (about 2 minutes in total). A fault refunds the payment,
    /// so a short database or Redis outage must not cost the customer their booking.
    /// Each attempt runs in its own outbox transaction and DbContext, so it reads fresh data.
    /// </summary>
    public static readonly TimeSpan[] RetryIntervals =
    [
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15),
        TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)
    ];

    /// <summary>Sets the endpoint name.</summary>
    public ConfirmPaidReservationConsumerDefinition()
    {
        EndpointName = QueueName;
    }
}
