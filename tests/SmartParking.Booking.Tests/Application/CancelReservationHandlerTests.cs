using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Common.Security;
using SmartParking.Booking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Tests.Application;

public class CancelReservationHandlerTests
{
    private readonly Mock<IReservationRepository> _repoMock = new();
    private readonly Mock<IParkingSlotGateway> _gatewayMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();
    private readonly Mock<INotificationSender> _notifMock = new();
    private readonly Mock<IBookingEventPublisher> _eventsMock;
    private readonly CancelReservationCommandHandler _handler;

    public CancelReservationHandlerTests()
    {
        _eventsMock = new Mock<IBookingEventPublisher>();
        _handler = new CancelReservationCommandHandler(
            _repoMock.Object,
            _gatewayMock.Object,
            _uowMock.Object,
            _notifMock.Object,
            new LotAccess(_gatewayMock.Object),
            _eventsMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValid_ShouldMarkCancelledAndReleaseSlotHold()
    {
        var resId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotId, "A-01",
            userId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        _repoMock.Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>())).ReturnsAsync(res);

        var cmd = new CancelReservationCommand(resId, new LotCaller(userId, false, false, false));
        var result = await _handler.Handle(cmd, CancellationToken.None);

        result.Status.Should().Be("Cancelled");
        result.CancellationRefundPercent.Should().Be(100);
        _gatewayMock.Verify(g => g.ReleaseSlotHoldAsync(slotId, res.Id, It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _notifMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenPaymentClientSettlesSynchronouslyAfterSave_ShouldPopulateRefundMetadata()
    {
        var userId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(3);
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            userId, "51A-12345", "car4",
            start, start.AddHours(2), 60_000);
        res.MarkAsConfirmed();

        var callOrder = new List<string>();
        _repoMock.Setup(r => r.GetByIdAsync(res.Id, It.IsAny<CancellationToken>())).ReturnsAsync(res);
        _uowMock.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => callOrder.Add("SaveChanges"))
            .ReturnsAsync(1);

        var paymentClient = new Mock<IPaymentStatusClient>();
        paymentClient.Setup(p => p.SettleReservationDepositsAsync(res.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => callOrder.Add("SettleDeposits"))
            .ReturnsAsync(new DepositSettlementResult(60_000, 60_000, 0, "Wallet"));

        var handler = new CancelReservationCommandHandler(
            _repoMock.Object,
            _gatewayMock.Object,
            _uowMock.Object,
            _notifMock.Object,
            new LotAccess(_gatewayMock.Object),
            _eventsMock.Object,
            paymentClient.Object);

        var result = await handler.Handle(new CancelReservationCommand(res.Id, new LotCaller(userId, false, false, false)), CancellationToken.None);

        callOrder.Should().Equal("SaveChanges", "SettleDeposits");
        result.Status.Should().Be("Cancelled");
        result.CancellationRefundPercent.Should().Be(100);
        result.RefundAmount.Should().Be(60_000);
        result.RefundChannel.Should().Be("Wallet");
        result.CreatedAt.Should().Be(res.CreatedAt);
    }

    [Fact]
    public async Task Handle_WhenSynchronousSettlementReturnsNull_ShouldStillSucceedCancellation()
    {
        var userId = Guid.NewGuid();
        var start = DateTime.UtcNow.AddHours(3);
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            userId, "51A-12345", "car4",
            start, start.AddHours(2), 60_000);
        res.MarkAsConfirmed();

        _repoMock.Setup(r => r.GetByIdAsync(res.Id, It.IsAny<CancellationToken>())).ReturnsAsync(res);
        var paymentClient = new Mock<IPaymentStatusClient>();
        paymentClient.Setup(p => p.SettleReservationDepositsAsync(res.Id, 100, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepositSettlementResult?)null);

        var handler = new CancelReservationCommandHandler(
            _repoMock.Object,
            _gatewayMock.Object,
            _uowMock.Object,
            _notifMock.Object,
            new LotAccess(_gatewayMock.Object),
            _eventsMock.Object,
            paymentClient.Object);

        var result = await handler.Handle(new CancelReservationCommand(res.Id, new LotCaller(userId, false, false, false)), CancellationToken.None);

        result.Status.Should().Be("Cancelled");
        result.CancellationRefundPercent.Should().Be(100);
        result.RefundAmount.Should().BeNull();
        result.RefundChannel.Should().BeNull();
    }

    [Fact]
    public async Task Handle_WhenDifferentUserAndNotStaff_ShouldThrowNotFoundException()
    {
        var resId = Guid.NewGuid();
        var ownerUserId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            ownerUserId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        _repoMock.Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>())).ReturnsAsync(res);

        var cmd = new CancelReservationCommand(resId, new LotCaller(otherUserId, false, false, false));
        var act = () => _handler.Handle(cmd, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }
}
