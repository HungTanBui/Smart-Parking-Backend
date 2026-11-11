using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Features.Reservations.Commands.CancelReservation;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using Xunit;

using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Tests.Reservations;

/// <summary>
/// Unit tests for CancelReservationCommandHandler covering authorization, cancellation transitions, and slot releasing.
/// </summary>
public class CancelReservationHandlerTests
{
    private readonly Mock<IReservationRepository> _reservationRepoMock = new();
    private readonly Mock<IParkingSlotRepository> _slotRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<INotificationSender> _notificationsMock = new();
    private readonly Mock<IParkingLotRepository> _lotRepoMock = new();
    private readonly Mock<IStaffAssignmentRepository> _assignmentRepoMock = new();
    private readonly CancelReservationCommandHandler _handler;

    public CancelReservationHandlerTests()
    {
        _handler = new CancelReservationCommandHandler(
            _reservationRepoMock.Object,
            _slotRepoMock.Object,
            _unitOfWorkMock.Object,
            _notificationsMock.Object,
            new LotAccess(_lotRepoMock.Object, _assignmentRepoMock.Object));
    }

    private static LotCaller AsUser(Guid id) => new(id, IsAdmin: false, IsManager: false, IsStaff: false);

    [Fact]
    public async Task Handle_WhenValidPendingReservation_ShouldCancelAndReleaseSlot()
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
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000);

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

        var command = new CancelReservationCommand(reservation.Id, AsUser(userId));

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be("Cancelled");

        reservation.Status.Should().Be(ReservationStatus.Cancelled);
        slot.Status.Should().Be(SlotStatus.Available);
        _notificationsMock.Verify(n => n.SendAsync(
            It.Is<NotificationMessage>(m => m.UserId == userId && m.DedupKey == $"reservation:{reservation.Id}:cancelled"
                && m.Body.Contains($"**{reservation.ReservationCode}**") && m.Body.Contains($"**{reservation.SlotCode}**") && m.LinkUrl == null),
            It.IsAny<CancellationToken>()), Times.Once);
        slot.ReservedByUserId.Should().BeNull();

        _reservationRepoMock.Verify(r => r.Update(reservation), Times.Once);
        _slotRepoMock.Verify(s => s.UpdateAsync(slot, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenReservationNotFound_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        var resId = Guid.NewGuid();
        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(resId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Reservation?)null);

        var command = new CancelReservationCommand(resId, AsUser(Guid.NewGuid()));

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Handle_WhenUserNotOwner_ShouldThrowNotFound()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var callerId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B-05",
            ownerId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var command = new CancelReservationCommand(reservation.Id, AsUser(callerId));

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert: someone else's reservation answers like a missing one (H14)
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Handle_WhenCallerIsAdmin_ShouldAllowCancelEvenIfNotOwner()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var slotId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotId, "B-05",
            ownerId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000);

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        _slotRepoMock
            .Setup(s => s.GetByIdAsync(slotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSlot?)null);

        var command = new CancelReservationCommand(reservation.Id, new LotCaller(staffId, IsAdmin: true, IsManager: false, IsStaff: false));

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Status.Should().Be("Cancelled");
        reservation.Status.Should().Be(ReservationStatus.Cancelled);
    }

    [Fact]
    public async Task Handle_WhenCallerIsStaffOnDutyAtTheLot_ShouldThrowNotFound()
    {
        // Arrange: doc Parking/58 does not let staff cancel a customer's booking
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            lotId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B-05",
            Guid.NewGuid(), "51A-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000);
        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);
        _assignmentRepoMock
            .Setup(r => r.GetActiveAssignmentsByStaffIdAsync(staffId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([StaffAssignment.Create(staffId, lotId)]);

        // Act
        var act = () => _handler.Handle(
            new CancelReservationCommand(reservation.Id, new LotCaller(staffId, false, false, IsStaff: true)), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
        reservation.Status.Should().Be(ReservationStatus.Pending);
    }

    [Fact]
    public async Task Handle_WhenReservationNotInPendingStatus_ShouldThrowBusinessRuleException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "B-05",
            userId, "51A-99999", "car4",
            DateTime.UtcNow.AddHours(1), DateTime.UtcNow.AddHours(2), 30_000);

        reservation.MarkAsConfirmed();

        _reservationRepoMock
            .Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservation);

        var command = new CancelReservationCommand(reservation.Id, AsUser(userId));

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        var ex = await act.Should().ThrowAsync<BusinessRuleException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_RESERVATION_CANNOT_BE_CANCELLED);
    }
}

