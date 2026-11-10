using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// The confirm endpoint trusts only Payment Service: completed and for the full amount, owned by the caller,
/// safe to call twice, and a payment that arrived after the hold expired is reported, not silently accepted.
/// </summary>
public class ConfirmReservationPaymentHandlerTests
{
    private readonly Mock<IReservationRepository> _reservations = new();
    private readonly Mock<IParkingSlotRepository> _slots = new();
    private readonly Mock<IPaymentStatusClient> _payments = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<INotificationSender> _notifications = new();
    private readonly Guid _userId = Guid.NewGuid();

    private ConfirmReservationPaymentCommandHandler Handler() =>
        new(_reservations.Object, _slots.Object, _payments.Object, _unitOfWork.Object, NullLogger<ConfirmReservationPaymentCommandHandler>.Instance, _notifications.Object);

    private Reservation Pending(int holdMinutes = 15)
    {
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", _userId, "51A-12345", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), 50_000, holdMinutes);
        _reservations.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        return reservation;
    }

    private void Paid(Reservation reservation, string status, long amount) =>
        _payments.Setup(p => p.GetLatestForReservationAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo(status, amount, DateTime.UtcNow));

    [Fact]
    public async Task CompletedForTheFullAmount_ConfirmsAndSaves()
    {
        var reservation = Pending();
        Paid(reservation, "Completed", 50_000);

        var result = await Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, _userId), CancellationToken.None);

        result.Status.Should().Be("Confirmed");
        result.ConfirmedAt.Should().NotBeNull();
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SecondCall_ReturnsTheConfirmedReservation_WithoutAskingPaymentAgain()
    {
        var reservation = Pending();
        Paid(reservation, "Completed", 50_000);
        await Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, _userId), CancellationToken.None);

        var again = await Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, _userId), CancellationToken.None);

        again.Status.Should().Be("Confirmed");
        _payments.Verify(p => p.GetLatestForReservationAsync(reservation.Id, It.IsAny<CancellationToken>()), Times.Once);
        // Only the real status change notifies.
        _notifications.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m => m.DedupKey == $"reservation:{reservation.Id}:confirmed" && m.UserId == _userId && m.LinkUrl == "/history"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("Completed", 1_000L, "PAYMENT_AMOUNT_MISMATCH")]
    [InlineData("Pending", 50_000L, "PAYMENT_NOT_COMPLETED")]
    [InlineData("Failed", 50_000L, "PAYMENT_NOT_COMPLETED")]
    public async Task NotPaidInFull_IsRejected_AndStaysPending(string status, long amount, string errorCode)
    {
        var reservation = Pending();
        Paid(reservation, status, amount);

        var act = () => Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, _userId), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be(errorCode);
        reservation.Status.Should().Be(ReservationStatus.Pending);
    }

    [Fact]
    public async Task NoPaymentAtAll_IsNotCompleted()
    {
        var reservation = Pending();

        var act = () => Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, _userId), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be("PAYMENT_NOT_COMPLETED");
    }

    [Fact]
    public async Task SomeoneElsesReservation_LooksLikeItDoesNotExist()
    {
        var reservation = Pending();
        Paid(reservation, "Completed", 50_000);

        var act = () => Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<KeyNotFoundException>();
        reservation.Status.Should().Be(ReservationStatus.Pending);
    }

    [Fact]
    public async Task PaidAfterTheHoldLapsed_ButSomeoneElseBookedTheSlot_IsReportedForRefund_NotDoubleBooked()
    {
        var reservation = Pending(holdMinutes: -1); // still Pending: the worker has not run yet
        Paid(reservation, "Completed", 50_000);
        _reservations
            .Setup(r => r.HasOverlappingReservationAsync(reservation.SlotId, reservation.StartTime, reservation.EndTime, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var act = () => Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, _userId), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be("RESERVATION_EXPIRED_PAID");
        reservation.Status.Should().Be(ReservationStatus.Pending);
    }

    [Fact]
    public async Task PaidAfterTheHoldLapsed_SlotStillFree_IsConfirmed()
    {
        var reservation = Pending(holdMinutes: -1);
        Paid(reservation, "Completed", 50_000);

        var result = await Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, _userId), CancellationToken.None);

        result.Status.Should().Be("Confirmed");
    }

    [Fact]
    public async Task PaidInFull_ButTheSagaIsRefundingThePayment_IsNotConfirmed()
    {
        // e.g. the saga's confirm command faulted and the money is going back to the wallet.
        var reservation = Pending();
        Paid(reservation, "Completed", 50_000);
        _reservations.Setup(r => r.IsPaymentRefundStartedAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var act = () => Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, _userId), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be("RESERVATION_EXPIRED_PAID");
        reservation.Status.Should().Be(ReservationStatus.Pending);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PaidAfterTheHoldExpired_IsReportedForRefund()
    {
        var reservation = Pending(holdMinutes: -1);
        reservation.MarkAsExpired();
        Paid(reservation, "Completed", 50_000);

        var act = () => Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, _userId), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be("RESERVATION_EXPIRED_PAID");
        reservation.Status.Should().Be(ReservationStatus.Expired);
    }

    [Fact]
    public async Task PaidAfterTheHoldExpired_EvenWithTheSlotFree_IsNotConfirmedHere()
    {
        // Only the booking saga confirms late payments: the payment may already have been refunded to the wallet.
        var reservation = Pending(holdMinutes: -1);
        reservation.MarkAsExpired();
        Paid(reservation, "Completed", 50_000);
        _slots.Setup(s => s.GetByIdAsync(reservation.SlotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ParkingSlot.Create(reservation.ParkingLotId, reservation.FloorId, reservation.ZoneId, "A-01", 1, 0, 0, 0, 0));

        var act = () => Handler().Handle(new ConfirmReservationPaymentCommand(reservation.Id, _userId), CancellationToken.None);

        (await act.Should().ThrowAsync<BusinessRuleException>()).Which.ErrorCode.Should().Be("RESERVATION_EXPIRED_PAID");
        reservation.Status.Should().Be(ReservationStatus.Expired);
        _slots.Verify(s => s.UpdateAsync(It.IsAny<ParkingSlot>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
