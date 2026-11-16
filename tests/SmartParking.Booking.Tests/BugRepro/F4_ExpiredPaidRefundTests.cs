// Bug: F4 (money)
// Expected: when the customer's payment completes after the hold expired, Booking answers RESERVATION_EXPIRED_PAID
//           AND asks Payment to refund the wallet exactly once (no money may be kept for a booking that does not exist).
// Fix at:  src/Services/Booking/SmartParking.Booking.Application/Features/Reservations/Commands/ConfirmReservationPayment/ConfirmReservationPaymentCommand.cs
//          (Handle, Expired branch ~line 73-80: logs "refund needed" and throws, nothing requests the refund)
// Owner:   Trần Đình Quốc Hưng
// Note:    Booking has no refund abstraction today. The test builds the handler through its constructor with auto-mocked
//          dependencies (RefundProbe) and treats any call or message whose name contains "Refund" as the refund request,
//          so it stays valid whatever abstraction the fix introduces (client method, MassTransit publish, MediatR command).
using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Booking.Tests.BugRepro;

[Trait("Category", "BugRepro")]
[Trait("Bug", "F4")]
public class F4_ExpiredPaidRefundTests
{
    [Fact]
    public async Task Handle_WhenPaidAfterReservationExpired_ShouldRequestExactlyOneRefund()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var reservation = ReservationFactory.Expired(userId, DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(3), total: 50_000);

        var probe = new RefundProbe();
        probe.Mock<IReservationRepository>()
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);
        probe.Mock<IPaymentStatusClient>()
            .Setup(p => p.GetLatestForReservationAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 50_000, DateTime.UtcNow));
        var handler = probe.Build<ConfirmReservationPaymentCommandHandler>();

        // Act
        var act = () => handler.Handle(new ConfirmReservationPaymentCommand(reservation.Id, userId), CancellationToken.None);
        await act.Should().ThrowAsync<BusinessRuleException>("the customer is still told the booking expired");

        // Assert
        probe.RefundCalls().Should().HaveCount(1,
            "F4: RESERVATION_EXPIRED_PAID promises a refund but none was requested (dependencies touched: {0})", probe.Describe());
    }
}
