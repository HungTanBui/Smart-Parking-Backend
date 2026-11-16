using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.CreatePendingReservation;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Domain.ValueObjects;

namespace SmartParking.Booking.Tests.Application;

public class CreatePendingReservationHandlerTests
{
    private readonly Mock<IReservationRepository> _reservationRepoMock = new();
    private readonly Mock<IParkingSlotGateway> _slotGatewayMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly CreatePendingReservationCommandHandler _handler;

    public CreatePendingReservationHandlerTests()
    {
        _handler = new CreatePendingReservationCommandHandler(
            _reservationRepoMock.Object,
            _slotGatewayMock.Object,
            _unitOfWorkMock.Object,
            _notificationsMock.Object,
            NullLogger<CreatePendingReservationCommandHandler>.Instance);
    }

    [Fact]
    public async Task Handle_WhenUserAlreadyHasActivePending_ShouldThrowBusinessRuleException()
    {
        var userId = Guid.NewGuid();
        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var cmd = new CreatePendingReservationCommand(
            userId, Guid.NewGuid(), Guid.NewGuid(), "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));

        var act = () => _handler.Handle(cmd, CancellationToken.None);
        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task Handle_WhenSlotHasOverlappingBooking_ShouldThrowBusinessRuleException()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "car4", "Available", lotId, "Bãi A", true, true, string.Empty));

        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));

        var act = () => _handler.Handle(cmd, CancellationToken.None);
        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Fact]
    public async Task Handle_WhenHoldSlotFails_ShouldMarkReservationAsFailedAndThrow()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        Reservation? savedReservation = null;

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", Guid.NewGuid(), 1, Guid.NewGuid(), "Zone A", "car4", "Available", lotId, "Bãi A", true, true, string.Empty));

        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        _reservationRepoMock
            .Setup(r => r.AddAsync(It.IsAny<Reservation>(), It.IsAny<CancellationToken>()))
            .Callback<Reservation, CancellationToken>((r, _) => savedReservation = r)
            .Returns(Task.CompletedTask);

        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(false, "Ô đỗ hiện đang bận.", string.Empty, Guid.Empty, Guid.Empty));

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));

        var act = () => _handler.Handle(cmd, CancellationToken.None);
        await act.Should().ThrowAsync<BusinessRuleException>();

        savedReservation.Should().NotBeNull();
        savedReservation!.Status.Should().Be(ReservationStatus.Failed);
        savedReservation.FailureReason.Should().Be("Ô đỗ hiện đang bận.");
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Handle_WhenValid_ShouldSavePendingHoldSlotAndNotify()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", floorId, 1, zoneId, "Zone A", "car4", "Available", lotId, "Bãi A", true, true, string.Empty));

        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "Giữ ô đỗ thành công.", "A-01", floorId, zoneId));

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2));

        var result = await _handler.Handle(cmd, CancellationToken.None);

        result.Should().NotBeNull();
        result.Status.Should().Be("Pending");
        result.SlotCode.Should().Be("A-01");
        _notificationsMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenFutureBookingOnAvailableSlot_ShouldHoldSlotFor15Minutes()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", floorId, 1, zoneId, "Zone A", "car4", "Available", lotId, "Bãi A", true, true, string.Empty));

        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        _slotGatewayMock
            .Setup(g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SlotHoldResult(true, "Giữ ô đỗ thành công.", "A-01", floorId, zoneId));

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4",
            DateTime.UtcNow.AddHours(2), DateTime.UtcNow.AddHours(4));

        var result = await _handler.Handle(cmd, CancellationToken.None);

        result.Should().NotBeNull();
        result.Status.Should().Be("Pending");
        _slotGatewayMock.Verify(
            g => g.HoldSlotAsync(slotId, It.IsAny<Guid>(), It.IsAny<DateTime>(), userId, "51A-12345", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WhenFutureBookingOnCurrentlyOccupiedSlotWithoutOverlap_ShouldSucceedWithoutPhysicalHold()
    {
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        _reservationRepoMock
            .Setup(r => r.HasActivePendingReservationAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetBookableSlotAsync(slotId, lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookableSlotInfo(
                slotId, "A-01", floorId, 1, zoneId, "Zone A", "car4", "Occupied", lotId, "Bãi A", true, false, "Ô đỗ hiện không ở trạng thái sẵn sàng."));

        _reservationRepoMock
            .Setup(r => r.HasOverlappingReservationAsync(slotId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _slotGatewayMock
            .Setup(g => g.GetLotPricingAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PricingTerms.Default);

        var cmd = new CreatePendingReservationCommand(
            userId, lotId, slotId, "51A-12345", "car4",
            DateTime.UtcNow.AddHours(3), DateTime.UtcNow.AddHours(5));

        var result = await _handler.Handle(cmd, CancellationToken.None);

        result.Should().NotBeNull();
        result.Status.Should().Be("Pending");
        result.SlotCode.Should().Be("A-01");
        _slotGatewayMock.Verify(
            g => g.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
