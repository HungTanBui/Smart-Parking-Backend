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

        var cmd = new ConfirmReservationCommand(resId);
        var result = await _handler.Handle(cmd, CancellationToken.None);

        result.Status.Should().Be("Confirmed");
        _gatewayMock.Verify(g => g.HoldSlotAsync(slotId, res.Id, res.EndTime, userId, "51A-12345", It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _notifMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(10_000)]
    [InlineData(49_999)]
    [InlineData(60_000)]
    public async Task Handle_WhenPaidAmountDiffersFromTotal_ShouldNotConfirm(long paid)
    {
        var resId = Guid.NewGuid();
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            Guid.NewGuid(), "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);
        _repoMock.Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>())).ReturnsAsync(res);

        var act = () => _handler.Handle(new ConfirmReservationCommand(resId, paid), CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>();
        res.Status.Should().Be(ReservationStatus.Pending);
        _uowMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenPaidAmountEqualsTotal_ShouldConfirm()
    {
        var resId = Guid.NewGuid();
        var res = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            Guid.NewGuid(), "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);
        _repoMock.Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>())).ReturnsAsync(res);

        var result = await _handler.Handle(new ConfirmReservationCommand(resId, 50_000m), CancellationToken.None);

        result.Status.Should().Be("Confirmed");
    }

    [Fact]
    public async Task PaymentReservationConsumers_ShouldSendConfirmAndExpireCommands()
    {
        var senderMock = new Mock<MediatR.ISender>();
        var succeededConsumer = new SmartParking.Booking.Infrastructure.Consumers.PaymentSucceededReservationConsumer(
            senderMock.Object,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SmartParking.Booking.Infrastructure.Consumers.PaymentSucceededReservationConsumer>.Instance,
            Mock.Of<IBookingEventPublisher>());
        var expiredConsumer = new SmartParking.Booking.Infrastructure.Consumers.PaymentExpiredReservationConsumer(
            senderMock.Object,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SmartParking.Booking.Infrastructure.Consumers.PaymentExpiredReservationConsumer>.Instance);

        var reservationId = Guid.NewGuid();
        var succeededCtx = new Mock<MassTransit.ConsumeContext<SmartParking.Shared.Contracts.Events.Payment.PaymentSucceededEvent>>();
        succeededCtx.SetupGet(c => c.Message).Returns(new SmartParking.Shared.Contracts.Events.Payment.PaymentSucceededEvent(
            Guid.NewGuid(), "TXN-1", reservationId.ToString(), Guid.NewGuid(), 50_000m, "PayOs", "BookingDeposit", DateTime.UtcNow));
        succeededCtx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await succeededConsumer.Consume(succeededCtx.Object);

        senderMock.Verify(s => s.Send(
            It.Is<ConfirmReservationCommand>(c => c.ReservationId == reservationId && c.PaidAmount == 50_000m),
            It.IsAny<CancellationToken>()), Times.Once);

        var expiredCtx = new Mock<MassTransit.ConsumeContext<SmartParking.Shared.Contracts.Events.Payment.PaymentExpiredEvent>>();
        expiredCtx.SetupGet(c => c.Message).Returns(new SmartParking.Shared.Contracts.Events.Payment.PaymentExpiredEvent(
            Guid.NewGuid(), "TXN-2", reservationId.ToString(), DateTime.UtcNow));
        expiredCtx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await expiredConsumer.Consume(expiredCtx.Object);

        senderMock.Verify(s => s.Send(
            It.IsAny<SmartParking.Booking.Application.Features.Reservations.Commands.ExpirePendingReservations.ExpirePendingReservationsCommand>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
