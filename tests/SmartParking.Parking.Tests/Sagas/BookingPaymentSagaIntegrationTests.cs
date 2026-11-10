using FluentAssertions;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Infrastructure.Persistence.Sagas;
using SmartParking.Parking.Infrastructure.Sagas;
using SmartParking.Parking.Tests.Infrastructure;
using SmartParking.Shared.Contracts.Events.Booking;
using Xunit;

namespace SmartParking.Parking.Tests.Sagas;

/// <summary>
/// The booking saga in the real Parking host against SQL Server (LocalDB): EF outbox, EF saga repository with
/// rowversion, the confirm consumer and its retry, wired exactly as in production. Only the transport is in-memory.
/// Bookings are placed 30+ days ahead on their own slots so other API tests sharing the database are not affected.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class BookingPaymentSagaIntegrationTests
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(45);
    private const long Price = 70_000;

    private readonly ParkingApiFactory _factory;

    public BookingPaymentSagaIntegrationTests(ParkingApiFactory factory)
    {
        _factory = factory;
        _ = factory.Server; // start the host (and its bus) before the first test publishes
    }

    /// <summary>A seeded active slot, a different one per call so tests never compete for the same window.</summary>
    private static int _slotCursor;

    private async Task<ParkingSlot> FreeSlotAsync() => await _factory.WithDbAsync(async db =>
    {
        var slots = await db.ParkingSlots.AsNoTracking()
            .Where(s => s.IsActive && s.DeletedAt == null && s.Status == SlotStatus.Available)
            .OrderBy(s => s.Id)
            .Skip(100)
            .Take(50)
            .ToListAsync();
        slots.Should().NotBeEmpty("the seeded lots provide spare slots");
        return slots[Interlocked.Increment(ref _slotCursor) % slots.Count];
    });

    /// <summary>Saves a reservation through the unit of work, like the API does, so its event goes through the outbox.</summary>
    private async Task<Reservation> CreateAsync(ParkingSlot slot, Guid userId, int startInDays, int holdMinutes = 15,
        Action<Reservation>? change = null)
    {
        var start = DateTime.UtcNow.Date.AddDays(startInDays).AddHours(3);
        var reservation = Reservation.CreatePending(
            slot.ParkingLotId, slot.FloorId, slot.ZoneId, slot.Id, slot.SlotCode, userId, "51A-88888", "car4",
            start, start.AddHours(2), Price, holdMinutes);
        change?.Invoke(reservation);

        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IReservationRepository>().AddAsync(reservation);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        return reservation;
    }

    private Task PayAsync(Reservation reservation, Guid paymentId, Guid payerId) =>
        _factory.Services.GetRequiredService<IBus>().Publish(
            new BookingPaymentSucceededEvent(reservation.Id, paymentId, payerId, Price, "Wallet", DateTime.UtcNow));

    private Task<BookingPaymentState?> SagaAsync(Guid reservationId) => _factory.WithDbAsync(db =>
        db.BookingPaymentStates.AsNoTracking().SingleOrDefaultAsync(s => s.CorrelationId == reservationId));

    private Task<Reservation?> ReservationAsync(Guid id) => _factory.WithDbAsync(db =>
        db.Reservations.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id));

    private static async Task<T> EventuallyAsync<T>(Func<Task<T>> read, Func<T, bool> done, string what)
    {
        var deadline = DateTime.UtcNow + WaitLimit;
        T value;
        do
        {
            value = await read();
            if (done(value))
            {
                return value;
            }
            await Task.Delay(250);
        } while (DateTime.UtcNow < deadline);

        throw new TimeoutException($"Timed out waiting for {what}; last value: {System.Text.Json.JsonSerializer.Serialize(value)}");
    }

    [Fact]
    public async Task NewReservation_StartsASagaRow_ThroughTheOutbox()
    {
        var userId = Guid.NewGuid();
        var reservation = await CreateAsync(await FreeSlotAsync(), userId, startInDays: 31);

        var saga = await EventuallyAsync(() => SagaAsync(reservation.Id), s => s != null, "the saga row");

        saga!.CurrentState.Should().Be("AwaitingPayment");
        saga.OwnerUserId.Should().Be(userId);
        saga.TotalAmount.Should().Be(Price);
        saga.RowVersion.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Payment_ConfirmsTheReservationInTheDatabase_AndTheSagaEndsConfirmed()
    {
        var userId = Guid.NewGuid();
        var reservation = await CreateAsync(await FreeSlotAsync(), userId, startInDays: 32);
        await EventuallyAsync(() => SagaAsync(reservation.Id), s => s != null, "the saga row");
        var paymentId = Guid.NewGuid();

        await PayAsync(reservation, paymentId, userId);

        var confirmed = await EventuallyAsync(() => ReservationAsync(reservation.Id), r => r!.Status == ReservationStatus.Confirmed, "the reservation to be confirmed");
        confirmed!.ConfirmedAt.Should().NotBeNull();
        var saga = await EventuallyAsync(() => SagaAsync(reservation.Id), s => s!.CurrentState == "Confirmed", "the saga to reach Confirmed");
        saga!.PaymentId.Should().Be(paymentId);
        saga.PayerUserId.Should().Be(userId);
    }

    [Fact]
    public async Task PaymentRacingTheCreatedEvent_StillConfirms_WithBothEventsApplied()
    {
        // Payment and ReservationCreated hit the saga at about the same time: one insert loses on the primary key
        // or the rowversion and is retried, and both must end up applied.
        var userId = Guid.NewGuid();
        var reservation = await CreateAsync(await FreeSlotAsync(), userId, startInDays: 33);
        var paymentId = Guid.NewGuid();

        await PayAsync(reservation, paymentId, userId);

        var saga = await EventuallyAsync(() => SagaAsync(reservation.Id),
            s => s is { CurrentState: "Confirmed", OwnerUserId: not null }, "the saga to be Confirmed with the owner filled in");
        saga!.PaymentId.Should().Be(paymentId);
        saga.TotalAmount.Should().Be(Price);
        (await ReservationAsync(reservation.Id))!.Status.Should().Be(ReservationStatus.Confirmed);
    }

    [Fact]
    public async Task PaymentAfterTheHoldExpired_SlotStillFree_IsConfirmedLate()
    {
        var userId = Guid.NewGuid();
        var reservation = await CreateAsync(await FreeSlotAsync(), userId, startInDays: 34, holdMinutes: -1,
            change: r => r.MarkAsExpired());
        await EventuallyAsync(() => SagaAsync(reservation.Id), s => s != null, "the saga row");

        await PayAsync(reservation, Guid.NewGuid(), userId);

        await EventuallyAsync(() => ReservationAsync(reservation.Id), r => r!.Status == ReservationStatus.Confirmed, "the late confirmation");
        await EventuallyAsync(() => SagaAsync(reservation.Id), s => s!.CurrentState == "Confirmed", "the saga to reach Confirmed");
    }

    [Fact]
    public async Task PaymentAfterSomeoneElseTookTheSlot_ClosesTheReservation_AndStartsTheRefund()
    {
        var slot = await FreeSlotAsync();
        var other = await CreateAsync(slot, Guid.NewGuid(), startInDays: 35, change: r => r.MarkAsConfirmed());
        var userId = Guid.NewGuid();
        // Same window, hold already lapsed, still Pending: the expiry worker has not run yet.
        var reservation = await CreateAsync(slot, userId, startInDays: 35, holdMinutes: -1);
        await EventuallyAsync(() => SagaAsync(reservation.Id), s => s != null, "the saga row");
        var paymentId = Guid.NewGuid();

        await PayAsync(reservation, paymentId, userId);

        var saga = await EventuallyAsync(() => SagaAsync(reservation.Id), s => s!.CurrentState == "RefundPending", "the refund to start");
        saga!.PaymentId.Should().Be(paymentId);
        (await ReservationAsync(reservation.Id))!.Status.Should().Be(ReservationStatus.Expired);
        (await ReservationAsync(other.Id))!.Status.Should().Be(ReservationStatus.Confirmed);

        // Nothing may confirm it any more: the shared confirm rule reads the saga table.
        using var scope = _factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IReservationRepository>().IsPaymentRefundStartedAsync(reservation.Id))
            .Should().BeTrue();
    }

    [Fact]
    public async Task RefundCompleted_ClosesTheSaga()
    {
        var slot = await FreeSlotAsync();
        await CreateAsync(slot, Guid.NewGuid(), startInDays: 36, change: r => r.MarkAsConfirmed());
        var userId = Guid.NewGuid();
        var reservation = await CreateAsync(slot, userId, startInDays: 36, holdMinutes: -1);
        await EventuallyAsync(() => SagaAsync(reservation.Id), s => s != null, "the saga row");
        var paymentId = Guid.NewGuid();
        await PayAsync(reservation, paymentId, userId);
        await EventuallyAsync(() => SagaAsync(reservation.Id), s => s!.CurrentState == "RefundPending", "the refund to start");

        await _factory.Services.GetRequiredService<IBus>().Publish(
            new BookingRefundedEvent(reservation.Id, paymentId, userId, Price, DateTime.UtcNow));

        await EventuallyAsync(() => SagaAsync(reservation.Id), s => s!.CurrentState == "Refunded", "the saga to reach Refunded");
    }

    [Fact]
    public void ConfirmEndpoint_RetriesOutsideTheOutbox_SoEachAttemptGetsAFreshTransaction()
    {
        // A retry inside the outbox would reuse the same transaction and stale tracked entities, then fault
        // and refund a payment that a fresh attempt could have confirmed.
        var probe = System.Text.Json.JsonSerializer.Serialize(_factory.Services.GetRequiredService<IBus>().GetProbeResult());
        var endpoint = probe.IndexOf($"\"name\":\"{ConfirmPaidReservationConsumerDefinition.QueueName}\"", StringComparison.Ordinal);
        endpoint.Should().BePositive("the confirm endpoint should exist");
        var pipeline = probe[endpoint..];
        var consumer = pipeline.IndexOf(nameof(ConfirmPaidReservationConsumer), StringComparison.Ordinal);
        var outbox = pipeline.IndexOf("\"filterType\":\"outbox\"", StringComparison.Ordinal);
        var retry = pipeline.IndexOf("\"filterType\":\"retry\"", StringComparison.Ordinal);

        outbox.Should().BePositive().And.BeLessThan(consumer);
        retry.Should().BePositive().And.BeLessThan(outbox);
    }
}
