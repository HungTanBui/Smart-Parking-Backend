using FluentAssertions;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;

namespace SmartParking.Parking.Tests.Domain;

/// <summary>
/// Tests for <see cref="ParkingSlot"/>.
/// </summary>
public class ParkingSlotTests
{
    /// <summary>
    /// Verifies create fallbacks, admin status transitions without a safety switch, and reserving without a plate.
    /// </summary>
    [Fact]
    public void ParkingSlot_CreateFallbacks_AdminStatus_AndReserveWithoutPlate()
    {
        var slot = ParkingSlot.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "G-A01", 1, 0, 0, 0, 0,
            orientation: null, width: 0f, height: 0f);
        slot.Orientation.Should().Be("vertical");
        slot.Width.Should().Be(2.5f);
        slot.Height.Should().Be(5.0f);

        slot.UpdateStatus(SlotStatus.Occupied, "51A-111.11");
        slot.ApplyAdminStatus(SlotStatus.Reserved, applySafetySwitch: true, out var prev1, out var armed1);
        armed1.Should().BeFalse();
        prev1.Should().Be(SlotStatus.Occupied);

        slot.ApplyAdminStatus(SlotStatus.Reserved, applySafetySwitch: false, out var prevSame, out _);
        prevSame.Should().BeNull();

        slot.MarkAsReserved(Guid.NewGuid(), null, DateTime.UtcNow.AddMinutes(10));
        slot.CurrentPlateNumber.Should().BeNull();
    }
}
