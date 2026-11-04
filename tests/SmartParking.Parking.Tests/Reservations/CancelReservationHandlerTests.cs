using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Unit tests for CancelReservationCommandHandler covering authorization, cancellation transitions,
/// refund policies (>1h vs <=1h), timeout clearing, and slot releasing.
/// </summary>
public class CancelReservationHandlerTests
{
    private readonly Mock<IReservationRepository> _reservationRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IBookingTimeoutService> _bookingTimeoutServiceMock = new();
    private readonly CancelReservationCommandHandler _handler;

    public CancelReservationHandlerTests()
    {
        _handler = new CancelReservationCommandHandler(
            _reservationRepoMock.Object,
            _slotRepoMock.Object,
            _unitOfWorkMock.Object,
            _bookingTimeoutServiceMock.Object);
    }

    [Fact]
    public async Task Handle_WhenValidPendingReservation_ShouldCancelAndReleaseSlot_AndClearTimeout()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slotId = Guid.NewGuid();

        var reservation = Reservation.CreatePending(
            lotId, floorId, zoneId, slotId, "B-05",
            userId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(2), DateTime.UtcNow.AddHours(3), 30_000);

        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "B-05", 5, 0, 0, 0, 0);
        slot.MarkAsReserved(userId, "51A-99999", reservation.HoldExpiresAt);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        _slotRepoMock
            .Setup(s => s.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new CancelReservationCommand(reservation.Id, userId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Data.Status.Should().Be("CANCELLED");
        result.Data.RefundStatus.Should().Be("NO_REFUND");
        result.Data.RefundAmount.Should().Be(0);
        result.Reservation.Status.Should().Be("Cancelled");

        reservation.Status.Should().Be(ReservationStatus.Cancelled);
        slot.Status.Should().Be(SlotStatus.Available);
        slot.ReservedByUserId.Should().BeNull();

        _reservationRepoMock.Verify(r => r.Update(reservation), Times.Once);
        _slotRepoMock.Verify(s => s.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _bookingTimeoutServiceMock.Verify(b => b.ClearTimeoutAsync(reservation.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenConfirmedReservation_CancelledMoreThanOneHourBeforeStart_ShouldRefund100Percent()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slotId = Guid.NewGuid();

        var reservation = Reservation.CreatePending(
            lotId, floorId, zoneId, slotId, "B-05",
            userId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(3), DateTime.UtcNow.AddHours(5), 550_000);
        reservation.MarkAsConfirmed();

        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "B-05", 5, 0, 0, 0, 0);
        slot.MarkAsReserved(userId, "51A-99999", reservation.HoldExpiresAt);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        _slotRepoMock
            .Setup(s => s.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new CancelReservationCommand(reservation.Id, userId, reason: "Bận việc đột xuất");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Data.Status.Should().Be("CANCELLED");
        result.Data.RefundStatus.Should().Be("FULL_REFUND");
        result.Data.RefundAmount.Should().Be(550_000);
        result.Message.Should().Be(ErrorCodes.MSG_RESERVATION_CANCEL_FULL_REFUND);

        reservation.Status.Should().Be(ReservationStatus.Cancelled);
        reservation.CancellationReason.Should().Be("Bận việc đột xuất");
        reservation.RefundStatus.Should().Be("FULL_REFUND");
        reservation.RefundAmount.Should().Be(550_000);

        slot.Status.Should().Be(SlotStatus.Available);
        slot.ReservedByUserId.Should().BeNull();
    }

    [Fact]
    public async Task Handle_WhenConfirmedReservation_CancelledLessThanOrEqualToOneHourBeforeStart_ShouldNotRefund()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slotId = Guid.NewGuid();

        // Starts in 40 minutes (<= 1 hour)
        var reservation = Reservation.CreatePending(
            lotId, floorId, zoneId, slotId, "B-05",
            userId, "51A-99999", "car4",
            DateTime.UtcNow.AddMinutes(40), DateTime.UtcNow.AddHours(2), 550_000);
        reservation.MarkAsConfirmed();

        var slot = ParkingSlot.Create(lotId, floorId, zoneId, "B-05", 5, 0, 0, 0, 0);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        _slotRepoMock
            .Setup(s => s.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new CancelReservationCommand(reservation.Id, userId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Data.Status.Should().Be("CANCELLED");
        result.Data.RefundStatus.Should().Be("NO_REFUND");
        result.Data.RefundAmount.Should().Be(0);
        result.Message.Should().Be(ErrorCodes.MSG_RESERVATION_CANCEL_NO_REFUND);

        reservation.RefundStatus.Should().Be("NO_REFUND");
        reservation.RefundAmount.Should().Be(0);
    }

    [Fact]
    public async Task Handle_WhenBookingIdentifierIsReservationCode_ShouldFindAndCancel()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var slotId = Guid.NewGuid();

        var reservation = Reservation.CreatePending(
            lotId, floorId, zoneId, slotId, "B-05",
            userId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(3), DateTime.UtcNow.AddHours(4), 100_000);

        _reservationRepoMock
            .Setup(r => r.GetByCodeAsync(reservation.ReservationCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new CancelReservationCommand(reservation.ReservationCode, userId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Data.BookingId.Should().Be(reservation.ReservationCode);
        result.Data.Status.Should().Be("CANCELLED");
        reservation.Status.Should().Be(ReservationStatus.Cancelled);
    }

    [Fact]
    public async Task Handle_WhenReservationNotFound_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        var resId = Guid.NewGuid();
        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Reservation?)null);

        var command = new CancelReservationCommand(resId, Guid.NewGuid());

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Handle_WhenUserNotOwnerAndNotStaffOrAdmin_ShouldThrowUnauthorizedExceptionWithForbiddenCode()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var callerId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B-05",
            ownerId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(2), DateTime.UtcNow.AddHours(3), 30_000);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var command = new CancelReservationCommand(reservation.Id, callerId, isStaffOrAdmin: false);

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<UnauthorizedException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_FORBIDDEN);
    }

    [Fact]
    public async Task Handle_WhenUserIsStaffOrAdmin_ShouldAllowCancelEvenIfNotOwner()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotId, "B-05",
            ownerId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(2), DateTime.UtcNow.AddHours(3), 30_000);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        _slotRepoMock
            .Setup(s => s.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSlot?)null);

        var command = new CancelReservationCommand(reservation.Id, staffId, isStaffOrAdmin: true);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Data.Status.Should().Be("CANCELLED");
        reservation.Status.Should().Be(ReservationStatus.Cancelled);
    }

    [Fact]
    public async Task Handle_WhenReservationAlreadyCancelled_ShouldThrowBusinessRuleExceptionWithAlreadyCancelledCode()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B-05",
            userId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(2), DateTime.UtcNow.AddHours(3), 30_000);

        reservation.MarkAsCancelled("Previously cancelled", "NO_REFUND", 0);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var command = new CancelReservationCommand(reservation.Id, userId);

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_RESERVATION_ALREADY_CANCELLED);
    }

    [Fact]
    public async Task Handle_WhenReservationExpired_ShouldThrowBusinessRuleExceptionWithExpiredCode()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B-05",
            userId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(2), DateTime.UtcNow.AddHours(3), 30_000);

        reservation.MarkAsExpired();

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var command = new CancelReservationCommand(reservation.Id, userId);

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_RESERVATION_EXPIRED);
    }

    [Fact]
    public async Task Handle_WhenPastEndTime_ShouldThrowBusinessRuleExceptionWithTimePassedCode()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B-05",
            userId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(-3), DateTime.UtcNow.AddHours(-1), 30_000);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var command = new CancelReservationCommand(reservation.Id, userId);

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_RESERVATION_TIME_PASSED);
    }
}
