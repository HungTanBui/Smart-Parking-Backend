using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// A payment that reaches an expired reservation confirms it only when the slot can still be given to it;
/// otherwise nothing changes and the saga refunds the payment.
/// </summary>
public class LatePaymentConfirmationTests
{
    private readonly Mock<IReservationRepository> _reservations = new();
    private readonly Mock<IParkingSlotRepository> _slots = new();
    private readonly Guid _userId = Guid.NewGuid();

    private Reservation Expired(DateTime startUtc)
    {
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", _userId, "51A-12345", "car4",
            startUtc, startUtc.AddHours(2), 50_000, holdDurationMinutes: -1);
        reservation.MarkAsExpired();
        return reservation;
    }

    private ParkingSlot Slot(Reservation reservation, SlotStatus status)
    {
        var slot = ParkingSlot.Create(reservation.ParkingLotId, reservation.FloorId, reservation.ZoneId, "A-01", 1, 0, 0, 0, 0, SlotType.Standard, false, status);
        _slots.Setup(s => s.GetByIdAsync(reservation.SlotId, It.IsAny<CancellationToken>())).ReturnsAsync(slot);
        return slot;
    }

    private Task<bool> TryConfirm(Reservation reservation) =>
        PaymentCheck.TryConfirmLatePaymentAsync(reservation, _reservations.Object, _slots.Object, CancellationToken.None);

    [Fact]
    public async Task BookingAlreadyOver_IsNotConfirmed_AndTheSlotIsLeftAlone()
    {
        var reservation = Expired(DateTime.UtcNow.AddHours(-3)); // ended an hour ago
        var slot = Slot(reservation, SlotStatus.Available);

        (await TryConfirm(reservation)).Should().BeFalse();
        reservation.Status.Should().Be(ReservationStatus.Expired);
        slot.Status.Should().Be(SlotStatus.Available);
    }

    [Fact]
    public async Task StartedButNotOver_SlotAvailable_IsConfirmed_AndTakesTheSlot()
    {
        var reservation = Expired(DateTime.UtcNow.AddMinutes(-30));
        var slot = Slot(reservation, SlotStatus.Available);

        (await TryConfirm(reservation)).Should().BeTrue();
        slot.Status.Should().Be(SlotStatus.Reserved);
    }

    [Fact]
    public async Task NotExpired_IsLeftUnchanged()
    {
        var pending = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", _userId, "51A-12345", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), 50_000, 15);
        Slot(pending, SlotStatus.Available);

        (await TryConfirm(pending)).Should().BeFalse();
        pending.Status.Should().Be(ReservationStatus.Pending);
    }

    [Fact]
    public async Task TheRegularConfirm_UsedByRestAndTheWorker_CannotConfirmAnExpiredReservation()
    {
        var reservation = Expired(DateTime.UtcNow.AddHours(1));
        Slot(reservation, SlotStatus.Available);

        var act = () => PaymentCheck.TryConfirmAsync(reservation, _reservations.Object, _slots.Object, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        reservation.Status.Should().Be(ReservationStatus.Expired);
    }

    [Fact]
    public async Task SlotRemovedByTheOwner_IsNotConfirmed()
    {
        var reservation = Expired(DateTime.UtcNow.AddHours(1));
        Slot(reservation, SlotStatus.Available).Delete(Guid.NewGuid());

        (await TryConfirm(reservation)).Should().BeFalse();
        reservation.Status.Should().Be(ReservationStatus.Expired);
    }

    [Fact]
    public void MarkAsConfirmedAfterLatePayment_FromExpired_Confirms()
    {
        var reservation = Expired(DateTime.UtcNow.AddHours(1));

        reservation.MarkAsConfirmedAfterLatePayment();

        reservation.Status.Should().Be(ReservationStatus.Confirmed);
        reservation.ConfirmedAt.Should().NotBeNull();
    }

    [Fact]
    public void MarkAsConfirmedAfterLatePayment_FromAnyOtherStatus_Throws()
    {
        var pending = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", _userId, "51A-12345", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), 50_000, 15);
        var cancelled = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", _userId, "51A-12345", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), 50_000, 15);
        cancelled.MarkAsCancelled();
        var confirmed = Expired(DateTime.UtcNow.AddHours(1));
        confirmed.MarkAsConfirmedAfterLatePayment();

        foreach (var reservation in new[] { pending, cancelled, confirmed })
        {
            var act = () => reservation.MarkAsConfirmedAfterLatePayment();
            act.Should().Throw<InvalidOperationException>();
        }
    }

    [Fact]
    public async Task LaterBooking_SlotStillFree_IsConfirmed_WithoutTakingTheSlotNow()
    {
        var reservation = Expired(DateTime.UtcNow.AddHours(3));
        var slot = Slot(reservation, SlotStatus.Occupied); // someone parks there now; the booking starts later

        var confirmed = await TryConfirm(reservation);

        confirmed.Should().BeTrue();
        reservation.Status.Should().Be(ReservationStatus.Confirmed);
        slot.Status.Should().Be(SlotStatus.Occupied);
        _slots.Verify(s => s.UpdateAsync(It.IsAny<ParkingSlot>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task BookingStartingSoon_SlotAvailable_IsConfirmed_AndTakesTheSlot()
    {
        var reservation = Expired(DateTime.UtcNow.AddMinutes(5));
        var slot = Slot(reservation, SlotStatus.Available);

        var confirmed = await TryConfirm(reservation);

        confirmed.Should().BeTrue();
        reservation.Status.Should().Be(ReservationStatus.Confirmed);
        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.ReservedByUserId.Should().Be(_userId);
        _slots.Verify(s => s.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SomeoneElseBookedTheWindow_IsNotConfirmed()
    {
        var reservation = Expired(DateTime.UtcNow.AddHours(1));
        Slot(reservation, SlotStatus.Available);
        _reservations
            .Setup(r => r.HasOverlappingReservationAsync(reservation.SlotId, reservation.StartTime, reservation.EndTime, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        (await TryConfirm(reservation)).Should().BeFalse();
        reservation.Status.Should().Be(ReservationStatus.Expired);
    }

    [Theory]
    [InlineData(SlotStatus.Occupied)]
    [InlineData(SlotStatus.Reserved)]
    public async Task BookingStartingSoon_SlotNoLongerFree_IsNotConfirmed(SlotStatus status)
    {
        var reservation = Expired(DateTime.UtcNow.AddMinutes(5));
        var slot = Slot(reservation, status);

        (await TryConfirm(reservation)).Should().BeFalse();
        reservation.Status.Should().Be(ReservationStatus.Expired);
        slot.Status.Should().Be(status);
    }

    [Theory]
    [InlineData(SlotStatus.Maintenance)]
    [InlineData(SlotStatus.Unavailable)]
    public async Task SlotOutOfService_IsNotConfirmed(SlotStatus status)
    {
        var reservation = Expired(DateTime.UtcNow.AddHours(3));
        Slot(reservation, status);

        (await TryConfirm(reservation)).Should().BeFalse();
        reservation.Status.Should().Be(ReservationStatus.Expired);
    }

    [Fact]
    public async Task SlotMissing_IsNotConfirmed()
    {
        var reservation = Expired(DateTime.UtcNow.AddHours(1));

        (await TryConfirm(reservation)).Should().BeFalse();
        reservation.Status.Should().Be(ReservationStatus.Expired);
    }
}
