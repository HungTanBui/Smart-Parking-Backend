using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Tests.Domain;

public class ParkingZoneTests
{
    [Fact]
    public void Create_WithValidParameters_ShouldInitializePropertiesCorrectly()
    {
        // Arrange
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();
        var zoneCode = "  zone-a  ";
        var zoneName = "  Khu Vực A - Xe Sedan  ";
        var description = "  Dành cho xe 4-5 chỗ  ";

        // Act
        var zone = ParkingZone.Create(
            lotId,
            floorId,
            zoneCode,
            zoneName,
            description
        );

        // Assert
        zone.Id.Should().NotBeEmpty();
        zone.ParkingLotId.Should().Be(lotId);
        zone.FloorId.Should().Be(floorId);
        zone.ZoneCode.Should().Be("ZONE-A");
        zone.ZoneName.Should().Be("Khu Vực A - Xe Sedan");
        zone.Description.Should().Be("Dành cho xe 4-5 chỗ");
        zone.Slots.Should().BeEmpty();
    }

    [Fact]
    public void Create_WithNullDescription_ShouldHaveNullDescription()
    {
        var lotId = Guid.NewGuid();
        var floorId = Guid.NewGuid();

        var zone = ParkingZone.Create(lotId, floorId, "ZONE-B", "Khu B", null);

        zone.Description.Should().BeNull();
    }
}
