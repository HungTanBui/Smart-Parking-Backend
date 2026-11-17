using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservationPayment;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Booking.Tests.Application;

public class ConfirmReservationPaymentHandlerTests
{
    private readonly Mock<IReservationRepository> _repoMock = new();
    private readonly Mock<IParkingSlotGateway> _gatewayMock = new();
    private readonly Mock<IPaymentStatusClient> _paymentsMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();
    private readonly Mock<INotificationSender> _notifMock = new();
    private readonly ConfirmReservationPaymentCommandHandler _handler;

    public ConfirmReservationPaymentHandlerTests()
    {
        _handler = new ConfirmReservationPaymentCommandHandler(
            _repoMock.Object,
            _gatewayMock.Object,
            _paymentsMock.Object,
            _uowMock.Object,
            NullLogger<ConfirmReservationPaymentCommandHandler>.Instance,
            _notifMock.Object,
            Mock.Of<IBookingEventPublisher>());
    }

    [Fact]
    public async Task Handle_WhenPaymentNotCompleted_ShouldThrowBusinessRuleException()
    {
        var resId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            userId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        _repoMock.Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>())).ReturnsAsync(res);
        _paymentsMock.Setup(p => p.GetLatestForReservationAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Pending", 50_000, null));

        var cmd = new ConfirmReservationPaymentCommand(resId, userId);
        var act = () => _handler.Handle(cmd, CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task Handle_WhenPaymentCompletedInFull_ShouldConfirm()
    {
        var userId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotId, "A-01",
            userId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        _repoMock.Setup(r => r.GetByIdAsync(res.Id, It.IsAny<CancellationToken>())).ReturnsAsync(res);
        _paymentsMock.Setup(p => p.GetLatestForReservationAsync(res.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 50_000, DateTime.UtcNow));

        var cmd = new ConfirmReservationPaymentCommand(res.Id, userId);
        var result = await _handler.Handle(cmd, CancellationToken.None);

        result.Status.Should().Be("Confirmed");
        _gatewayMock.Verify(g => g.HoldSlotAsync(slotId, res.Id, res.EndTime, userId, "51A-12345", It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _notifMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
