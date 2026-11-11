using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Booking.Tests.Application;

public class ConfirmReservationHandlerTests
{
    private readonly Mock<IReservationRepository> _repoMock = new();
    private readonly Mock<IParkingSlotGateway> _gatewayMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();
    private readonly Mock<INotificationSender> _notifMock = new();
    private readonly ConfirmReservationCommandHandler _handler;

    public ConfirmReservationHandlerTests()
    {
        _handler = new ConfirmReservationCommandHandler(
            _repoMock.Object,
            _gatewayMock.Object,
            _uowMock.Object,
            _notifMock.Object);
    }

    [Fact]
    public async Task Handle_WhenReservationNotFound_ShouldThrowNotFoundException()
    {
        _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Reservation?)null);

        var cmd = new ConfirmReservationCommand(Guid.NewGuid());
        var act = () => _handler.Handle(cmd, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_WhenValid_ShouldMarkConfirmedAndExtendHold()
    {
        var resId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotId, "A-01",
            userId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        _repoMock.Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>())).ReturnsAsync(res);

        var cmd = new ConfirmReservationCommand(resId, userId);
        var result = await _handler.Handle(cmd, CancellationToken.None);

        result.Status.Should().Be("Confirmed");
        _gatewayMock.Verify(g => g.HoldSlotAsync(slotId, res.Id, res.EndTime, userId, "51A-12345", It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _notifMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
