using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Unit tests for ConfirmReservationCommandHandler covering confirmation transitions, slot hold extension, authorization, and expiration checks.
/// </summary>
public class ConfirmReservationHandlerTests
{
    private readonly Mock<IReservationRepository> _reservationRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly ConfirmReservationCommandHandler _handler;

    public ConfirmReservationHandlerTests()
    {
        _handler = new ConfirmReservationCommandHandler(
            _reservationRepoMock.Object,
            _slotRepoMock.Object,
            _unitOfWorkMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValidPendingReservation_ShouldConfirmAndExtendSlotHold()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var startTime = DateTime.UtcNow.AddMinutes(30);
        var endTime = DateTime.UtcNow.AddHours(2);

        var reservation = Reservation.CreatePending(
            lotId, floorId, zoneId, slotId, "A-01",
            userId, "51F-12345", "car4",
            startTime, endTime, 50_000);

        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "A-01", 1, 0, 0, 0, 0);
        slot.MarkAsReserved(userId, "51F-12345", reservation.HoldExpiresAt);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        _slotRepoMock
            .Setup(s => s.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new ConfirmReservationCommand(reservation.Id, userId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be(ReservationStatus.Confirmed.ToString());
        reservation.Status.Should().Be(ReservationStatus.Confirmed);

        // Slot hold extended to reservation.EndTime
        slot.ReservedUntil.Should().Be(endTime);
        _reservationRepoMock.Verify(r => r.Update(reservation), Times.Once);
        _slotRepoMock.Verify(s => s.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenReservationNotFound_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        var nonExistentId = Guid.NewGuid();
        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(nonExistentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Reservation?)null);

        var command = new ConfirmReservationCommand(nonExistentId, Guid.NewGuid());

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>()
            .WithMessage(ErrorCodes.MSG_RESERVATION_NOT_FOUND);
    }

    [Fact]
    public async Task Handle_WhenUserNotOwnerAndNotStaffOrAdmin_ShouldThrowUnauthorizedException()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            ownerId, "51F-12345", "car4",
            DateTime.UtcNow.AddMinutes(30), DateTime.UtcNow.AddHours(2), 50_000);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var command = new ConfirmReservationCommand(reservation.Id, otherUserId, IsStaffOrAdmin: false);

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage("Bạn không có quyền thao tác trên lượt đặt chỗ này.");
    }

    [Fact]
    public async Task Handle_WhenStaffOrAdminConfirmsForDifferentUser_ShouldSucceed()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotId, "A-01",
            ownerId, "51F-12345", "car4",
            DateTime.UtcNow.AddMinutes(30), DateTime.UtcNow.AddHours(2), 50_000);

        var slot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01", 1, 0, 0, 0, 0);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        _slotRepoMock
            .Setup(s => s.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var command = new ConfirmReservationCommand(reservation.Id, staffId, IsStaffOrAdmin: true);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be(ReservationStatus.Confirmed.ToString());
    }

    [Fact]
    public async Task Handle_WhenReservationNotPending_ShouldThrowBusinessRuleException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "A-01",
            userId, "51F-12345", "car4",
            DateTime.UtcNow.AddMinutes(30), DateTime.UtcNow.AddHours(2), 50_000);

        reservation.MarkAsConfirmed(); // Already confirmed

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var command = new ConfirmReservationCommand(reservation.Id, userId);

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("*Chỉ có thể xác nhận lượt đặt chỗ ở trạng thái Pending*");
    }
}
