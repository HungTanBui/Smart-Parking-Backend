// Bug: BUG-02 (Booking side, money)
// Expected: (a) cancelling a reservation whose payment already completed must request a wallet refund exactly once;
//           (b) a PaymentSucceededEvent that arrives for a Cancelled reservation must request a refund, not be dropped.
// Fix at:  (a) src/Services/Booking/SmartParking.Booking.Application/Features/Reservations/Commands/CancelReservation/CancelReservationCommand.cs
//              (Handle ~line 70-82: cancels a Pending reservation without looking at payment status; no IPaymentStatusClient)
//          (b) src/Services/Booking/SmartParking.Booking.Infrastructure/Consumers/PaymentReservationConsumers.cs
//              (Consume, catch BusinessRuleException ~line 46-52: logs "Skipped" and drops the money)
// Owner:   Trần Đình Quốc Hưng (cancel); caoducphat / nguyenhongduy1122-ui (consumer)
// Note:    refund detection is abstraction-agnostic, see RefundProbe.
using FluentAssertions;
using MassTransit;
using MediatR;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Infrastructure.Consumers;
using SmartParking.Shared.Contracts.Events.Payment;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "BUG-02")]
public class BUG02_CancelPaidRefundTests
{
    [Fact]
    public async Task Handle_WhenManagerCancelsReservationWithCompletedPayment_ShouldRequestExactlyOneRefund()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var managerId = Guid.NewGuid();
        var reservation = ReservationFactory.Pending(ownerId, DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), total: 50_000);

        var probe = new RefundProbe();
        probe.Mock<IReservationRepository>()
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        probe.Mock<IPaymentStatusClient>()
            .Setup(p => p.GetLatestForReservationAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 50_000, DateTime.UtcNow));
        var gateway = probe.Mock<IParkingSlotGateway>();
        gateway.Setup(g => g.GetLotManagerIdAsync(reservation.ParkingLotId, It.IsAny<CancellationToken>())).ReturnsAsync(managerId);
        var handler = probe.Build<CancelReservationCommandHandler>(new LotAccess(gateway.Object));

        // Act
        await handler.Handle(
            new CancelReservationCommand(reservation.Id, new LotCaller(managerId, false, true, false)),
            CancellationToken.None);

        // Assert
        probe.RefundCalls().Should().HaveCount(1,
            "BUG-02: a manager cancelled a reservation whose payment completed and nobody asked Payment for a refund (dependencies touched: {0})",
            probe.Describe());
    }

    [Fact]
    public async Task Consume_WhenPaymentSucceededForCancelledReservation_ShouldRequestExactlyOneRefund()
    {
        // Arrange
        var reservationId = Guid.NewGuid();
        var probe = new RefundProbe();
        // The real handler rejects a non-Pending reservation with BusinessRuleException; the consumer swallows it today.
        probe.Mock<ISender>()
            .Setup(s => s.Send(It.IsAny<ConfirmReservationCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new BusinessRuleException("Chỉ có thể xác nhận lượt đặt chỗ ở trạng thái Pending (hiện tại: Cancelled)."));

        var ctx = new Mock<ConsumeContext<PaymentSucceededEvent>>();
        ctx.SetupGet(c => c.Message).Returns(new PaymentSucceededEvent(
            Guid.NewGuid(), "TXN-LATE", reservationId.ToString(), Guid.NewGuid(), 50_000m, "Wallet", "BookingDeposit", DateTime.UtcNow));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);
        probe.Register(ctx);
        var consumer = probe.Build<PaymentSucceededReservationConsumer>();

        // Act
        await consumer.Consume(ctx.Object);

        // Assert
        probe.RefundCalls().Should().HaveCount(1,
            "BUG-02: PaymentSucceeded for a Cancelled reservation was only logged as 'Skipped'; the customer's money is kept (dependencies touched: {0})",
            probe.Describe());
    }
}
