using SmartParking.Booking.Application.Interfaces;
// Bug: F1 (money)
// Expected: a PaymentSucceededEvent whose PaymentType is WalletTopup must never confirm a reservation, even when
//           its OrderReferenceId happens to be a reservation id.
// Fix at:  src/Services/Booking/SmartParking.Booking.Infrastructure/Consumers/PaymentReservationConsumers.cs
//          (Consume, ~line 24-37: the event is forwarded to ConfirmReservationCommand without looking at message.PaymentType)
// Owner:   caoducphat / nguyenhongduy1122-ui (consumer, per git blame); ConfirmReservationCommand is Trần Đình Quốc Hưng.
// Note:    the REST path ConfirmReservationPaymentCommand reads PaymentStatusInfo, which carries no payment type at all,
//          so it cannot be reproduced at unit level without inventing a contract; covered by the E2E script.
// Note:    the underpay half (paid amount < fee) is already rejected by ConfirmReservationCommandHandler, so no red test.
using FluentAssertions;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Infrastructure.Consumers;
using SmartParking.Shared.Contracts.Events.Payment;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

public class F1_WalletTopupConfirmTests
{
    [Fact]
    public async Task Consume_WhenPaymentIsWalletTopup_ShouldNotConfirmReservation()
    {
        // Arrange
        var reservationId = Guid.NewGuid();
        var sender = new Mock<ISender>();
        var consumer = new PaymentSucceededReservationConsumer(sender.Object, NullLogger<PaymentSucceededReservationConsumer>.Instance, Mock.Of<IBookingEventPublisher>());

        var ctx = new Mock<ConsumeContext<PaymentSucceededEvent>>();
        ctx.SetupGet(c => c.Message).Returns(new PaymentSucceededEvent(
            Guid.NewGuid(), "TXN-TOPUP", reservationId.ToString(), Guid.NewGuid(), 50_000m, "PayOs", "WalletTopup", DateTime.UtcNow));
        ctx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        // Act
        await consumer.Consume(ctx.Object);

        // Assert
        var confirmCalls = sender.Invocations.Count(i => i.Arguments.OfType<ConfirmReservationCommand>().Any());
        confirmCalls.Should().Be(0,
            "F1: a WalletTopup payment must not confirm a booking, but the consumer sent ConfirmReservationCommand " +
            "(Consume ignores message.PaymentType)");
    }
}
