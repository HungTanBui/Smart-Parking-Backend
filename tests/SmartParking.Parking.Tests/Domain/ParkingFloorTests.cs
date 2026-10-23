using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Tests.Domain;

public class ParkingFloorTests
{
    [Fact]
    public void Create_WithValidParameters_ShouldInitializePropertiesCorrectly()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var floorNumber = 1;
        var name = "  Tầng Hầm B1  ";
        var shortName = "  B1  ";
        var slotPrefix = "  B1-  ";
        var elevation = -3.5f;
        var isRooftop = false;

        // Act
        var floor = ParkingFloor.Create(
            lotId,
            floorNumber,
            name,
            shortName,
            slotPrefix,
            elevation,
            isRooftop
        );

        // Assert
        floor.Id.Should().NotBeEmpty();
        floor.ParkingLotId.Should().Be(lotId);
        floor.FloorNumber.Should().Be(floorNumber);
        floor.Name.Should().Be("Tầng Hầm B1");
        floor.ShortName.Should().Be("B1");
        floor.SlotPrefix.Should().Be("B1-");
        floor.Elevation.Should().Be(-3.5f);
        floor.IsRooftop.Should().BeFalse();
        floor.Zones.Should().BeEmpty();
        floor.Slots.Should().BeEmpty();
        floor.Status.Should().Be(FloorStatus.Open);
    }

    [Fact]
    public void ChangeStatus_ShouldStoreTrimmedReasonAndAudit()
    {
        // Arrange
        var floor = ParkingFloor.Create(Guid.NewGuid(), 0, "Tầng trệt", "G", "G", 0f);
        var adminId = Guid.NewGuid();

        // Act
        floor.ChangeStatus(FloorStatus.Maintenance, "  Sơn lại vạch  ", adminId);

        // Assert
        floor.Status.Should().Be(FloorStatus.Maintenance);
        floor.StatusReason.Should().Be("Sơn lại vạch");
        floor.StatusChangedBy.Should().Be(adminId);
        floor.StatusChangedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));

        // Act: reopening without a reason clears it
        floor.ChangeStatus(FloorStatus.Open, "   ", adminId);

        // Assert
        floor.Status.Should().Be(FloorStatus.Open);
        floor.StatusReason.Should().BeNull();
    }
}
