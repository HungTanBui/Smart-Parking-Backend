using FluentAssertions;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Sagas;
using SmartParking.Shared.Contracts.Events.Booking;
using SmartParking.Shared.Contracts.Events.Notification;
using Xunit;

namespace SmartParking.Parking.Tests.Sagas;

/// <summary>
/// The saga's confirm command: confirms what the payment covers, re-announces an existing confirmation,
/// and rejects (so the payment is refunded) everything else, closing a pending reservation it rejects.
/// </summary>
public sealed class ConfirmPaidReservationConsumerTests : IAsyncLifetime
{
    private readonly Mock<IReservationRepository> _reservations = new();
    private readonly Mock<IParkingSlotRepository> _slots = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IDistributedLockService> _locks = new();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _paymentId = Guid.NewGuid();
    private ServiceProvider _provider = null!;
    private ITestHarness _harness = null!;

    public async Task InitializeAsync()
    {
        _locks.Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan?>()))
            .ReturnsAsync(Mock.Of<IAsyncDisposable>());

        _provider = new ServiceCollection()
            .AddLogging()
            .AddScoped(_ => _reservations.Object)
            .AddScoped(_ => _slots.Object)
            .AddScoped(_ => _unitOfWork.Object)
            .AddSingleton(_ => _locks.Object)
            .AddMassTransitTestHarness(x => x.AddConsumer<ConfirmPaidReservationConsumer>())
            .BuildServiceProvider(true);
        _harness = _provider.GetRequiredService<ITestHarness>();
        _harness.TestTimeout = TimeSpan.FromSeconds(15);
        await _harness.Start();
    }

    public async Task DisposeAsync()
    {
        await _harness.Stop();
        await _provider.DisposeAsync();
    }

    private Reservation NewReservation(int holdMinutes = 15, DateTime? start = null)
    {
        var startUtc = start ?? DateTime.UtcNow.AddHours(1);
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", _userId, "51A-12345", "car4",
            startUtc, startUtc.AddHours(2), 50_000, holdMinutes);
        _reservations.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        return reservation;
    }

    private ParkingSlot Slot(Reservation reservation, SlotStatus status)
    {
        var slot = ParkingSlot.Create(reservation.ParkingLotId, reservation.FloorId, reservation.ZoneId, "A-01", 1, 0, 0, 0, 0, SlotType.Standard, false, status);
        _slots.Setup(s => s.GetByIdAsync(reservation.SlotId, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        return slot;
    }

    private async Task Confirm(Guid reservationId, decimal amount = 50_000)
    {
        await _harness.Bus.Publish(new ConfirmPaidReservation(reservationId, _paymentId, amount));
        (await _harness.Consumed.Any<ConfirmPaidReservation>()).Should().BeTrue();
        await _harness.InactivityTask;
    }

    private ReservationPaymentRejectedEvent? Rejection() =>
        _harness.Published.Select<ReservationPaymentRejectedEvent>().Select(m => m.Context!.Message).SingleOrDefault();

    [Fact]
    public async Task PendingAndPaidInFull_IsConfirmed_WithANotificationInTheSameCommit()
    {
        var reservation = NewReservation();
        Slot(reservation, SlotStatus.Available);

        await Confirm(reservation.Id);

        reservation.Status.Should().Be(ReservationStatus.Confirmed);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _harness.Published.Select<SendNotificationRequested>()
            .Should().ContainSingle(m => m.Context!.Message.DedupKey == $"reservation:{reservation.Id}:confirmed");
        Rejection().Should().BeNull();
        _locks.Verify(l => l.TryAcquireLockAsync($"lock:slot:{reservation.SlotId}", It.IsAny<TimeSpan?>()), Times.Once);
    }

    [Fact]
    public async Task AlreadyConfirmed_TellsTheSagaAgain_WithoutChangingAnything()
    {
        var reservation = NewReservation();
        reservation.MarkAsConfirmed();

        await Confirm(reservation.Id);

        _harness.Published.Select<ReservationConfirmedEvent>().Should().ContainSingle(m => m.Context!.Message.ReservationId == reservation.Id);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UnknownReservation_IsRejected()
    {
        await Confirm(Guid.NewGuid());

        Rejection()!.Reason.Should().Be(ConfirmPaidReservationConsumer.Reasons.NotFound);
    }

    [Fact]
    public async Task CancelledReservation_IsRejected()
    {
        var reservation = NewReservation();
        reservation.MarkAsCancelled();

        await Confirm(reservation.Id);

        Rejection()!.Should().Be(new ReservationPaymentRejectedEvent(reservation.Id, _paymentId, ConfirmPaidReservationConsumer.Reasons.NotPayable));
        reservation.Status.Should().Be(ReservationStatus.Cancelled);
    }

    [Fact]
    public async Task WrongAmount_IsRejected_AndThePendingReservationIsClosed_GivingBackItsSlot()
    {
        var reservation = NewReservation();
        var slot = Slot(reservation, SlotStatus.Available);
        slot.MarkAsReserved(_userId, reservation.PlateNumber, reservation.HoldExpiresAt); // held by this booking

        await Confirm(reservation.Id, amount: 1_000);

        Rejection()!.Reason.Should().Be(ConfirmPaidReservationConsumer.Reasons.AmountMismatch);
        // A second, correct payment would otherwise confirm it while this one is refunded.
        reservation.Status.Should().Be(ReservationStatus.Expired);
        slot.Status.Should().Be(SlotStatus.Available);
        _slots.Verify(s => s.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RejectingAPending_DoesNotFreeASlotHeldBySomeoneElse()
    {
        var reservation = NewReservation(holdMinutes: -1);
        var slot = Slot(reservation, SlotStatus.Available);
        slot.MarkAsReserved(Guid.NewGuid(), "30A-11111", DateTime.UtcNow.AddMinutes(10));
        _reservations
            .Setup(r => r.HasOverlappingReservationAsync(reservation.SlotId, reservation.StartTime, reservation.EndTime, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await Confirm(reservation.Id);

        reservation.Status.Should().Be(ReservationStatus.Expired);
        slot.Status.Should().Be(SlotStatus.Reserved);
    }

    [Fact]
    public async Task RefundAlreadyStarted_IsRejected_NeverConfirmed()
    {
        var reservation = NewReservation();
        Slot(reservation, SlotStatus.Available);
        _reservations.Setup(r => r.IsPaymentRefundStartedAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await Confirm(reservation.Id);

        reservation.Status.Should().Be(ReservationStatus.Expired);
        Rejection()!.Reason.Should().Be(ConfirmPaidReservationConsumer.Reasons.SlotUnavailable);
    }

    [Fact]
    public async Task PendingWhoseSlotWasTaken_IsRejected_AndClosed_SoNothingConfirmsItAfterTheRefund()
    {
        var reservation = NewReservation(holdMinutes: -1);
        Slot(reservation, SlotStatus.Available);
        _reservations
            .Setup(r => r.HasOverlappingReservationAsync(reservation.SlotId, reservation.StartTime, reservation.EndTime, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        await Confirm(reservation.Id);

        Rejection()!.Reason.Should().Be(ConfirmPaidReservationConsumer.Reasons.SlotUnavailable);
        reservation.Status.Should().Be(ReservationStatus.Expired);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExpiredButTheSlotIsStillFree_IsConfirmedLate()
    {
        var reservation = NewReservation(holdMinutes: -1);
        reservation.MarkAsExpired();
        Slot(reservation, SlotStatus.Available);

        await Confirm(reservation.Id);

        reservation.Status.Should().Be(ReservationStatus.Confirmed);
        Rejection().Should().BeNull();
    }

    [Fact]
    public async Task ExpiredAndTheBookingIsOver_IsRejected()
    {
        var reservation = NewReservation(holdMinutes: -1, start: DateTime.UtcNow.AddHours(-3));
        reservation.MarkAsExpired();
        Slot(reservation, SlotStatus.Available);

        await Confirm(reservation.Id);

        Rejection()!.Reason.Should().Be(ConfirmPaidReservationConsumer.Reasons.SlotUnavailable);
        reservation.Status.Should().Be(ReservationStatus.Expired);
    }

    [Fact]
    public async Task SlotLockedByAnotherRequest_FaultsForRetry_WithoutChangingAnything()
    {
        var reservation = NewReservation();
        _locks.Setup(l => l.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan?>())).ReturnsAsync((IAsyncDisposable?)null);

        await _harness.Bus.Publish(new ConfirmPaidReservation(reservation.Id, _paymentId, 50_000));

        (await _harness.Published.Any<Fault<ConfirmPaidReservation>>()).Should().BeTrue();
        reservation.Status.Should().Be(ReservationStatus.Pending);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
