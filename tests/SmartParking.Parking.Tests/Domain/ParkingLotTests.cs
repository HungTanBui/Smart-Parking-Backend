using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Tests.Domain;

public class ParkingLotTests
{
    [Fact]
    public void Create_WithValidParameters_ShouldInitializePropertiesCorrectly()
    {
        // Arrange
        var code = "  LOT-CENTRAL  ";
        var name = "  Tòa nhà Central Parking  ";
        var address = "  123 Nguyễn Huệ, Q.1, TP.HCM  ";
        var totalFloors = 5;
        var width = 100f;
        var depth = 50f;
        var floorHeight = 4.0f;

        // Act
        var lot = ParkingLot.Create(
            code,
            name,
            address,
            totalFloors,
            width,
            depth,
            floorHeight
        );

        // Assert
        lot.Id.Should().NotBeEmpty();
        lot.Code.Should().Be("LOT-CENTRAL");
        lot.Name.Should().Be("Tòa nhà Central Parking");
        lot.Address.Should().Be("123 Nguyễn Huệ, Q.1, TP.HCM");
        lot.TotalFloors.Should().Be(5);
        lot.Width.Should().Be(100f);
        lot.Depth.Should().Be(50f);
        lot.FloorHeight.Should().Be(4.0f);
        lot.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
        lot.TotalCapacity.Should().Be(0);
        lot.Floors.Should().BeEmpty();
        lot.Zones.Should().BeEmpty();
        lot.Slots.Should().BeEmpty();
    }

    [Fact]
    public void UpdateCapacity_ShouldUpdateTotalCapacity()
    {
        // Arrange
        var lot = ParkingLot.Create("LOT-01", "Bãi Đỗ A", "123 Đường B");

        // Act
        lot.UpdateCapacity(120);

        // Assert
        lot.TotalCapacity.Should().Be(120);
    }
}
