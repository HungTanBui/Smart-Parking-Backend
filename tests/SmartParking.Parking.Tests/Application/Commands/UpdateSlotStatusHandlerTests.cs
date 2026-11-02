using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Features.Slots.Commands.UpdateSlotStatus;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Tests.Application.Commands;

public class UpdateSlotStatusHandlerTests
{
    private readonly Mock<IParkingSlotRepository> _slotRepositoryMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly UpdateSlotStatusHandler _handler;

    public UpdateSlotStatusHandlerTests()
    {
        _slotRepositoryMock = new Mock<IParkingSlotRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _handler = new UpdateSlotStatusHandler(_slotRepositoryMock.Object, _unitOfWorkMock.Object);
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
        var reservedUntil = DateTime.UtcNow.AddHours(1);
        var command = new UpdateSlotStatusCommand(
            SlotCode: slotCode,
            NewStatus: SlotStatus.Reserved,
            PlateNumber: "51A-12345",
            ReservedByUserId: userId,
            ReservedUntil: reservedUntil,
            Reason: "Khách đặt chỗ online"
        );

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.SlotCode.Should().Be("A-01");
        result.Status.Should().Be(SlotStatus.Reserved);
        result.CurrentPlateNumber.Should().Be("51A-12345");
        result.ReservedByUserId.Should().Be(userId);
        result.ReservedUntil.Should().Be(reservedUntil);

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
    public async Task Handle_WhenReservedByUserIdIsNull_ShouldUseSystemSensorAsTriggeredBy()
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
            ReservedByUserId: null,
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
            ReservedByUserId: null,
            ReservedUntil: null,
            Reason: null
        );

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.ZoneCode.Should().Be("ZONE-VIP");
        result.ZoneName.Should().Be("Khu VIP");
    }
}
