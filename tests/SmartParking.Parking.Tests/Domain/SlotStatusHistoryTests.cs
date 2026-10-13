using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Tests.Domain;

public class SlotStatusHistoryTests
{
    [Fact]
    public void Create_WithValidParameters_ShouldSetPropertiesAndTimestamp()
    {
        // Arrange
        var slotId = Guid.NewGuid();
        var oldStatus = SlotStatus.Available;
        var newStatus = SlotStatus.Occupied;
        var reason = "  Xe vào đỗ tại chỗ  ";
        var triggeredBy = "  Camera-Sensor-01  ";
        var plateNumber = "  51F-999.88  ";

        // Act
        var history = SlotStatusHistory.Create(
            slotId,
            oldStatus,
            newStatus,
            reason,
            triggeredBy,
            plateNumber
        );

        // Assert
        history.SlotId.Should().Be(slotId);
        history.OldStatus.Should().Be(oldStatus);
        history.NewStatus.Should().Be(newStatus);
        history.ChangedReason.Should().Be("Xe vào đỗ tại chỗ");
        history.TriggeredBy.Should().Be("Camera-Sensor-01");
        history.PlateNumber.Should().Be("51F-999.88");
        history.ChangedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(2));
    }
}
