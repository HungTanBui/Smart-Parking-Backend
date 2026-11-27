using FluentAssertions;
using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Tests.Domain;

/// <summary>
/// Tests for <see cref="ParkingZone"/>.
/// </summary>
public class ParkingZoneTests
{
    /// <summary>
    /// Verifies that updating a zone with a blank description clears it and trims a non-blank one.
    /// </summary>
    [Fact]
    public void ParkingZone_Update_HandlesBlankAndTrimmedDescription()
    {
        var zone = ParkingZone.Create(Guid.NewGuid(), Guid.NewGuid(), "A", "Zone A");
        zone.Update("Zone A Updated", null);
        zone.Description.Should().BeNull();

        zone.Update("Zone A Updated", "  Trimmed  ");
        zone.Description.Should().Be("Trimmed");
    }
}
