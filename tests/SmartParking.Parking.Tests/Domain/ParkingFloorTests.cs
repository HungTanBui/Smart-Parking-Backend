using SmartParking.Parking.Domain.Entities;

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
    }
}
