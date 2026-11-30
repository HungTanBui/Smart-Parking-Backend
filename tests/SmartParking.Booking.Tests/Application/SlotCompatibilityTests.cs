using FluentAssertions;
using SmartParking.Booking.Application.Common;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Tests for <see cref="SlotCompatibility"/>.
/// </summary>
public class SlotCompatibilityTests
{
    /// <summary>
    /// Verifies null, whitespace, and case handling in <see cref="SlotCompatibility"/>.
    /// </summary>
    [Fact]
    public void SlotCompatibility_HandlesNullWhitespaceAndEngineTypes()
    {
        SlotCompatibility.IsEvSlot(null).Should().BeFalse();
        SlotCompatibility.IsEvSlot(" EV ").Should().BeTrue();
        SlotCompatibility.CanUseEvSlot(null).Should().BeFalse();
        SlotCompatibility.CanUseEvSlot("   ").Should().BeFalse();
        SlotCompatibility.CanUseEvSlot("hybrid").Should().BeTrue();
        SlotCompatibility.CanUseEvSlot("gas/oil").Should().BeFalse();
        SlotCompatibility.IsCompatible(null, null).Should().BeTrue();
        SlotCompatibility.IsCompatible("EV", null).Should().BeFalse();
    }
}
