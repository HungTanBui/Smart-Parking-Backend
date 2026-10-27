using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Tests.Domain;

public class ParkingSlotTests
{
    private readonly Guid _parkingLotId = Guid.NewGuid();
    private readonly Guid _floorId = Guid.NewGuid();
    private readonly Guid _zoneId = Guid.NewGuid();

    [Fact]
    public void Create_WithValidParameters_ShouldInitializePropertiesCorrectly()
    {
        // Arrange
        var slotCode = "  A-01  ";
        var slotNumber = 1;
        var x = 10.5f;
        var y = 0.0f;
        var z = -5.2f;
        var rotationY = 1.57f;

        // Act
        var slot = ParkingSlot.Create(
            _parkingLotId,
            _floorId,
            _zoneId,
            slotCode,
            slotNumber,
            x, y, z, rotationY,
            SlotType.VIP,
            isNearElevator: true,
            status: SlotStatus.Available
        );

        // Assert
        slot.Id.Should().NotBeEmpty();
        slot.ParkingLotId.Should().Be(_parkingLotId);
        slot.FloorId.Should().Be(_floorId);
        slot.ZoneId.Should().Be(_zoneId);
        slot.SlotCode.Should().Be("A-01");
        slot.SlotNumber.Should().Be(1);
        slot.PositionX.Should().Be(10.5f);
        slot.PositionY.Should().Be(0.0f);
        slot.PositionZ.Should().Be(-5.2f);
        slot.RotationY.Should().Be(1.57f);
        slot.SlotType.Should().Be(SlotType.VIP);
        slot.IsNearElevator.Should().BeTrue();
        slot.Status.Should().Be(SlotStatus.Available);
        slot.LastStatusChangedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
        slot.CurrentPlateNumber.Should().BeNull();
        slot.ReservedByUserId.Should().BeNull();
        slot.ReservedUntil.Should().BeNull();
    }

    [Fact]
    public void UpdateStatus_ShouldUpdateStatusAndRelatedInformation()
    {
        // Arrange
        var slot = ParkingSlot.Create(_parkingLotId, _floorId, _zoneId, "A-01", 1, 0, 0, 0, 0);
        var userId = Guid.NewGuid();
        var reservedUntil = DateTime.UtcNow.AddHours(2);
        var plateNumber = "  51F-123.45  ";

        // Act
        slot.UpdateStatus(SlotStatus.Reserved, plateNumber, userId, reservedUntil);

        // Assert
        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.CurrentPlateNumber.Should().Be("51F-123.45");
        slot.ReservedByUserId.Should().Be(userId);
        slot.ReservedUntil.Should().Be(reservedUntil);
        slot.LastStatusChangedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void UpdateStatus_WithNullPlateNumber_ShouldSetCurrentPlateNumberToNull()
    {
        // Arrange
        var slot = ParkingSlot.Create(_parkingLotId, _floorId, _zoneId, "A-01", 1, 0, 0, 0, 0);

        // Act
        slot.UpdateStatus(SlotStatus.Available, plateNumber: null);

        // Assert
        slot.Status.Should().Be(SlotStatus.Available);
        slot.CurrentPlateNumber.Should().BeNull();
    }

    [Fact]
    public void MarkAsOccupied_ShouldSetStatusToOccupiedAndPlateNumber()
    {
        // Arrange
        var slot = ParkingSlot.Create(_parkingLotId, _floorId, _zoneId, "B-02", 2, 0, 0, 0, 0);

        // Act
        slot.MarkAsOccupied(" 29A-999.99 ");

        // Assert
        slot.Status.Should().Be(SlotStatus.Occupied);
        slot.CurrentPlateNumber.Should().Be("29A-999.99");
        slot.LastStatusChangedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void MarkAsReserved_ShouldSetStatusToReservedAndReservationDetails()
    {
        // Arrange
        var slot = ParkingSlot.Create(_parkingLotId, _floorId, _zoneId, "C-03", 3, 0, 0, 0, 0);
        var userId = Guid.NewGuid();
        var until = DateTime.UtcNow.AddMinutes(30);

        // Act
        slot.MarkAsReserved(userId, " 30H-888.88 ", until);

        // Assert
        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.ReservedByUserId.Should().Be(userId);
        slot.CurrentPlateNumber.Should().Be("30H-888.88");
        slot.ReservedUntil.Should().Be(until);
        slot.LastStatusChangedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void MarkAsReserved_WithNullPlateNumber_ShouldSetCurrentPlateNumberToNull()
    {
        // Arrange
        var slot = ParkingSlot.Create(_parkingLotId, _floorId, _zoneId, "C-03", 3, 0, 0, 0, 0);
        var userId = Guid.NewGuid();
        var until = DateTime.UtcNow.AddMinutes(30);

        // Act
        slot.MarkAsReserved(userId, null, until);

        // Assert
        slot.Status.Should().Be(SlotStatus.Reserved);
        slot.ReservedByUserId.Should().Be(userId);
        slot.CurrentPlateNumber.Should().BeNull();
        slot.ReservedUntil.Should().Be(until);
    }

    [Fact]
    public void MarkAsAvailable_ShouldResetStateToAvailable()
    {
        // Arrange
        var slot = ParkingSlot.Create(_parkingLotId, _floorId, _zoneId, "D-04", 4, 0, 0, 0, 0);
        slot.MarkAsOccupied("51F-111.11");

        // Act
        slot.MarkAsAvailable();

        // Assert
        slot.Status.Should().Be(SlotStatus.Available);
        slot.CurrentPlateNumber.Should().BeNull();
        slot.ReservedByUserId.Should().BeNull();
        slot.ReservedUntil.Should().BeNull();
        slot.LastStatusChangedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void MarkAsMaintenance_ShouldSetStatusToMaintenanceAndClearAssignments()
    {
        // Arrange
        var slot = ParkingSlot.Create(_parkingLotId, _floorId, _zoneId, "E-05", 5, 0, 0, 0, 0);
        slot.MarkAsReserved(Guid.NewGuid(), "51F-222.22", DateTime.UtcNow.AddHours(1));

        // Act
        slot.MarkAsMaintenance();

        // Assert
        slot.Status.Should().Be(SlotStatus.Maintenance);
        slot.CurrentPlateNumber.Should().BeNull();
        slot.ReservedByUserId.Should().BeNull();
        slot.ReservedUntil.Should().BeNull();
        slot.LastStatusChangedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData(SlotStatus.Available, FloorStatus.Open, SlotStatus.Available)]
    [InlineData(SlotStatus.Available, FloorStatus.Maintenance, SlotStatus.Maintenance)]
    [InlineData(SlotStatus.Occupied, FloorStatus.Maintenance, SlotStatus.Occupied)]
    [InlineData(SlotStatus.Reserved, FloorStatus.Maintenance, SlotStatus.Reserved)]
    [InlineData(SlotStatus.Maintenance, FloorStatus.Open, SlotStatus.Maintenance)]
    public void EffectiveStatus_FreeSlotOfFloorUnderMaintenance_IsMaintenance(SlotStatus status, FloorStatus floorStatus, SlotStatus expected)
    {
        // Act
        var effective = ParkingSlot.EffectiveStatus(status, floorStatus);

        // Assert
        effective.Should().Be(expected);
    }
}
