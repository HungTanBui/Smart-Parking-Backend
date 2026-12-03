using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Common.Security;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application.Commands;

public class UpdateSlotStatusHandlerTests
{
    /// <summary>A second check-in cannot overwrite the car already occupying a slot.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Handle_WhenAlreadyOccupied_RejectsWithoutOverwritingPlate()
    {
        var lotId = Guid.NewGuid();
        var slot = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A-01", 1, 0, 0, 0, 0);
        slot.UpdateStatus(SlotStatus.Occupied, "51A-12345");
        _slotRepositoryMock.Setup(x => x.GetByCodeInLotAsync(lotId, "A-01", It.IsAny<CancellationToken>())).ReturnsAsync(slot);

        var act = () => _handler.Handle(new UpdateSlotStatusCommand("A-01", SlotStatus.Occupied, "51B-98765", LotId: lotId), CancellationToken.None);

        var error = (await act.Should().ThrowAsync<ConflictException>()).Which;
        error.ErrorCode.Should().Be("SLOT_OCCUPIED");
        slot.CurrentPlateNumber.Should().Be("51A-12345");
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private readonly Mock<IParkingSlotRepository> _slotRepositoryMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IParkingLotRepository> _lotRepositoryMock = new();
    private readonly Mock<IStaffAssignmentRepository> _assignmentRepositoryMock = new();
    private readonly UpdateSlotStatusHandler _handler;

    public UpdateSlotStatusHandlerTests()
    {
        _slotRepositoryMock = new Mock<IParkingSlotRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _assignmentRepositoryMock
            .Setup(r => r.GetActiveAssignmentsByStaffIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _handler = new UpdateSlotStatusHandler(
            _slotRepositoryMock.Object,
            new LotAccess(_lotRepositoryMock.Object, _assignmentRepositoryMock.Object),
            _unitOfWorkMock.Object);
    }

    [Fact]
    public async Task Handle_WhenSlotExists_ShouldUpdateStatusAddHistoryAndReturnDto()
    {
        // Arrange
        var slotCode = "A-01";
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var existingSlot = ParkingSlot.Create(lotId, floorId, zoneId, slotCode, 1, 0, 0, 0, 0);

        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        _slotRepositoryMock
            .Setup(r => r.UpdateAsync(It.IsAny<ParkingSlot>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        _unitOfWorkMock
            .Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var userId = Guid.NewGuid();
        var command = new UpdateSlotStatusCommand(
            SlotCode: slotCode,
            NewStatus: SlotStatus.Reserved,
            PlateNumber: "51A-12345",
            Reason: "Khách đặt chỗ online",
            Caller: new LotCaller(userId, IsAdmin: true, IsManager: false, IsStaff: false)
        );

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.SlotCode.Should().Be("A-01");
        result.Status.Should().Be(SlotStatus.Reserved);
        // The result is broadcast over SignalR, so it never carries the plate; a manual hold has no owner or end
        result.CurrentPlateNumber.Should().BeNull();
        result.ReservedByUserId.Should().BeNull();
        result.ReservedUntil.Should().BeNull();

        // Verify entity state
        existingSlot.Status.Should().Be(SlotStatus.Reserved);
        existingSlot.CurrentPlateNumber.Should().Be("51A-12345");
        existingSlot.StatusHistories.Should().HaveCount(1);
        var history = existingSlot.StatusHistories.First();
        history.OldStatus.Should().Be(SlotStatus.Available);
        history.NewStatus.Should().Be(SlotStatus.Reserved);
        history.ChangedReason.Should().Be("Khách đặt chỗ online");
        history.TriggeredBy.Should().Be(userId.ToString());
        history.PlateNumber.Should().Be("51A-12345");

        // Verify repository & unit of work calls
        _slotRepositoryMock.Verify(r => r.UpdateAsync(existingSlot, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenSlotNotFound_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        var nonExistentCode = "NON-EXISTENT";
        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(nonExistentCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingSlot?)null);

        var command = new UpdateSlotStatusCommand(
            SlotCode: nonExistentCode,
            NewStatus: SlotStatus.Occupied,
            PlateNumber: "51B-99999"
        );

        // Act
        var act = () => _handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>()
            .WithMessage(ParkingLotMessages.SlotNotFound);

        _slotRepositoryMock.Verify(r => r.UpdateAsync(It.IsAny<ParkingSlot>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WithoutCaller_ShouldUseSystemSensorAsTriggeredBy()
    {
        // Arrange
        var slotCode = "A-02";
        var existingSlot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), slotCode, 2, 0, 0, 0, 0);

        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        var command = new UpdateSlotStatusCommand(
            SlotCode: slotCode,
            NewStatus: SlotStatus.Occupied,
            PlateNumber: "30A-11111",
            Reason: "Cảm biến phát hiện xe vào"
        );

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Status.Should().Be(SlotStatus.Occupied);
        existingSlot.StatusHistories.Should().HaveCount(1);
        var history = existingSlot.StatusHistories.First();
        history.TriggeredBy.Should().Be("System/Sensor");
        history.PlateNumber.Should().Be("30A-11111");
        history.ChangedReason.Should().Be("Cảm biến phát hiện xe vào");
    }

    [Fact]
    public async Task Handle_WhenSlotHasZone_ShouldIncludeZoneCodeAndNameInDto()
    {
        var slotCode = "Z-99";
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var existingSlot = ParkingSlot.Create(lotId, floorId, zoneId, slotCode, 99, 0, 0, 0, 0);
        var zone = ParkingZone.Create(lotId, floorId, "ZONE-VIP", "Khu VIP");

        typeof(ParkingSlot).GetProperty(nameof(ParkingSlot.Zone))?.SetValue(existingSlot, zone);

        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync(slotCode, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        var command = new UpdateSlotStatusCommand(
            SlotCode: slotCode,
            NewStatus: SlotStatus.Available,
            PlateNumber: null,
            Reason: null
        );

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.ZoneCode.Should().Be("ZONE-VIP");
        result.ZoneName.Should().Be("Khu VIP");
    }

    [Fact]
    public async Task Handle_WhenCallerMayNotOperateTheLot_ShouldThrowForbidden()
    {
        var existingSlot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "F-01", 1, 0, 0, 0, 0);
        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync("F-01", It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        var command = new UpdateSlotStatusCommand("F-01", SlotStatus.Occupied, "30A-11111",
            Caller: new LotCaller(Guid.NewGuid(), IsAdmin: false, IsManager: false, IsStaff: true));

        var act = () => _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
        existingSlot.Status.Should().Be(SlotStatus.Available);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenFreeingASlotOfALiveConfirmedBooking_ShouldThrowConflict()
    {
        var existingSlot = ParkingSlot.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "R-01", 1, 0, 0, 0, 0);
        existingSlot.MarkAsReserved(Guid.NewGuid(), "30A-11111", DateTime.UtcNow.AddHours(1));
        _slotRepositoryMock
            .Setup(r => r.GetByCodeAsync("R-01", It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingSlot);

        var command = new UpdateSlotStatusCommand("R-01", SlotStatus.Available,
            Caller: new LotCaller(Guid.NewGuid(), IsAdmin: true, IsManager: false, IsStaff: false));

        var act = () => _handler.Handle(command, CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_SLOT_HAS_ACTIVE_RESERVATION);
        existingSlot.Status.Should().Be(SlotStatus.Reserved);
    }

    /// <summary>
    /// Verifies that a retryable check-out slot release passing <see cref="UpdateSlotStatusCommand.ExpectedCurrentPlate"/>
    /// does not evict a newer parked car or clear an active booking held for a different plate.
    /// </summary>
    [Fact]
    public async Task Handle_WhenExpectedCurrentPlateDiffers_LeavesNewVehicleOrBookingHoldIntact()
    {
        var lotId = Guid.NewGuid();
        var occupiedByNewCar = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A-10", 10, 0, 0, 0, 0);
        occupiedByNewCar.UpdateStatus(SlotStatus.Occupied, "51B-999.99");
        _slotRepositoryMock.Setup(r => r.GetInLotAsync(lotId, occupiedByNewCar.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(occupiedByNewCar);

        var occupiedResult = await _handler.Handle(
            new UpdateSlotStatusCommand(occupiedByNewCar.Id.ToString(), SlotStatus.Available, LotId: lotId, ExpectedCurrentPlate: "51A-111.11"),
            CancellationToken.None);

        occupiedResult.Status.Should().Be(SlotStatus.Occupied);
        occupiedByNewCar.Status.Should().Be(SlotStatus.Occupied);
        occupiedByNewCar.CurrentPlateNumber.Should().Be("51B-999.99");

        var reservedByOtherBooking = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A-11", 11, 0, 0, 0, 0);
        var ownerReservationId = Guid.NewGuid();
        reservedByOtherBooking.MarkAsReserved(Guid.NewGuid(), "51C-888.88", DateTime.UtcNow.AddHours(1), ownerReservationId);
        _slotRepositoryMock.Setup(r => r.GetInLotAsync(lotId, reservedByOtherBooking.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(reservedByOtherBooking);

        var reservedResult = await _handler.Handle(
            new UpdateSlotStatusCommand(reservedByOtherBooking.Id.ToString(), SlotStatus.Available, LotId: lotId, ExpectedCurrentPlate: "51A-111.11"),
            CancellationToken.None);

        reservedResult.Status.Should().Be(SlotStatus.Reserved);
        reservedByOtherBooking.ReservedByReservationId.Should().Be(ownerReservationId);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies that releasing a slot while a booking hold is still active preserves the hold's plate and reservation ownership.
    /// </summary>
    [Fact]
    public async Task Handle_WhenKeepReservedOnRelease_PreservesReservationOwnershipAndPlate()
    {
        var lotId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var until = DateTime.UtcNow.AddMinutes(30);
        var slot = ParkingSlot.Create(lotId, Guid.NewGuid(), Guid.NewGuid(), "A-12", 12, 0, 0, 0, 0);
        slot.MarkAsReserved(userId, "51A-123.45", until, reservationId);
        _slotRepositoryMock.Setup(r => r.GetByCodeInLotAsync(lotId, "A-12", It.IsAny<CancellationToken>()))
            .ReturnsAsync(slot);

        var result = await _handler.Handle(
            new UpdateSlotStatusCommand("A-12", SlotStatus.Available, LotId: lotId),
            CancellationToken.None);

        result.Status.Should().Be(SlotStatus.Reserved);
        slot.CurrentPlateNumber.Should().Be("51A-123.45");
        slot.ReservedByReservationId.Should().Be(reservationId);
    }
}
