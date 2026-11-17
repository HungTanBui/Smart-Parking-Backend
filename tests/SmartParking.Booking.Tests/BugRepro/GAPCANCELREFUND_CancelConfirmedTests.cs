// Feature gap: GAP-CANCEL-REFUND (wave 2)
// Expected (owner decision 15/11): cancelling a Confirmed (paid) reservation refunds 100% to the wallet when more than
//          1 hour before start, 0% when 1 hour or less before start; the cancel itself still succeeds; the refund is
//          issued exactly once even if cancel is called twice.
// Fix at:  src/Services/Booking/SmartParking.Booking.Application/Features/Reservations/Commands/CancelReservation/CancelReservationCommand.cs
//          (Handle ~line 73-82 rejects every non-Pending status; Reservation.MarkAsCancelled in Domain/Entities/Reservation.cs also only allows Pending)
// Owner:   Trần Đình Quốc Hưng
// Assumption (owner decides): inside the last hour the cancel is ACCEPTED with 0 refund (not rejected).
// Assumption: a refund request is any dependency call/message whose name contains "Refund"; its amount is the first
//          numeric argument or a property named *Amount* (RefundProbe). A refund call that carries no amount counts as non-zero.
using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

public class GAPCANCELREFUND_CancelConfirmedTests
{
    private const long Total = 80_000;

    private static (RefundProbe Probe, CancelReservationCommandHandler Handler, Reservation Reservation, CancelReservationCommand Command)
        Arrange(TimeSpan startsIn)
    {
        var userId = Guid.NewGuid();
        var start = DateTime.UtcNow.Add(startsIn);
        var reservation = ReservationFactory.Confirmed(userId, start, start.AddHours(2), Total);

        var probe = new RefundProbe();
        probe.Mock<IReservationRepository>()
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        var handler = probe.Build<CancelReservationCommandHandler>(
            new LotAccess(probe.Mock<SmartParking.Booking.Application.Interfaces.IParkingSlotGateway>().Object));
        var command = new CancelReservationCommand(reservation.Id, new LotCaller(userId, false, false, false));
        return (probe, handler, reservation, command);
    }

    [Fact]
    public async Task Cancel_WhenConfirmedMoreThanOneHourBeforeStart_ShouldCancelAndRefundFullAmountOnce()
    {
        // Arrange
        var (probe, handler, reservation, command) = Arrange(TimeSpan.FromHours(3));

        // Act
        var error = await Record.ExceptionAsync(() => handler.Handle(command, CancellationToken.None));

        // Assert
        error.Should().BeNull("GAP-CANCEL-REFUND: a paid (Confirmed) reservation more than 1 hour before start must be cancellable, but: {0}", error?.Message);
        reservation.Status.Should().Be(ReservationStatus.Cancelled);
        var refunds = probe.RefundCalls();
        refunds.Should().HaveCount(1, "GAP-CANCEL-REFUND: expected one 100% wallet refund request");
        // The request carries a percentage; Payment applies it to each completed deposit of the booking.
        refunds[0].Arguments.OfType<int>().First().Should().Be(100, "refund is 100% of the amount paid");
    }

    [Fact]
    public async Task Cancel_WhenConfirmedWithinOneHourOfStart_ShouldCancelWithZeroRefund()
    {
        // Arrange
        var (probe, handler, reservation, command) = Arrange(TimeSpan.FromMinutes(30));

        // Act
        var error = await Record.ExceptionAsync(() => handler.Handle(command, CancellationToken.None));

        // Assert
        error.Should().BeNull("GAP-CANCEL-REFUND: assumption: a paid reservation is still cancellable inside the last hour (0% refund), but: {0}", error?.Message);
        reservation.Status.Should().Be(ReservationStatus.Cancelled);
        probe.RefundCalls().Where(c => c.Amount() != 0m).Should().BeEmpty("GAP-CANCEL-REFUND: 0% refund inside the last hour");
    }

    [Fact]
    public async Task Cancel_WhenCalledTwice_ShouldRefundExactlyOnce()
    {
        // Arrange
        var (probe, handler, reservation, command) = Arrange(TimeSpan.FromHours(3));

        // Act
        var first = await Record.ExceptionAsync(() => handler.Handle(command, CancellationToken.None));
        _ = await Record.ExceptionAsync(() => handler.Handle(command, CancellationToken.None));

        // Assert
        first.Should().BeNull("GAP-CANCEL-REFUND: first cancel of a paid reservation must succeed, but: {0}", first?.Message);
        probe.RefundCalls().Should().HaveCount(1, "GAP-CANCEL-REFUND: refund must be issued exactly once");
    }
}
