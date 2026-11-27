using FluentAssertions;
using SmartParking.Booking.Application.Common;

namespace SmartParking.Booking.Tests.Application;

/// <summary>
/// Tests for <see cref="SlotBookingEligibility"/>.
/// </summary>
public class SlotBookingEligibilityTests
{
    /// <summary>
    /// Verifies vehicle compatibility, manual/auto-assign rules, and priority scoring in <see cref="SlotBookingEligibility"/>.
    /// </summary>
    [Fact]
    public void SlotBookingEligibility_VehicleCompatibilityAndPriority_BehaveAsExpected()
    {
        SlotBookingEligibility.IsEvVehicle(null).Should().BeFalse();
        SlotBookingEligibility.IsEvVehicle("   ").Should().BeFalse();
        SlotBookingEligibility.IsEvVehicle("ev").Should().BeTrue();
        SlotBookingEligibility.IsEvVehicle("hybrid").Should().BeTrue();

        SlotBookingEligibility.IsHandicapVehicle(null).Should().BeFalse();
        SlotBookingEligibility.IsHandicapVehicle("  ").Should().BeFalse();
        SlotBookingEligibility.IsHandicapVehicle("handicap").Should().BeTrue();
        SlotBookingEligibility.IsHandicapVehicle("disabled").Should().BeTrue();
        SlotBookingEligibility.IsHandicapVehicle("accessible").Should().BeTrue();
        SlotBookingEligibility.IsHandicapVehicle("car4").Should().BeFalse();

        SlotBookingEligibility.IsCompatibleForManualSelection(null, "car4").Should().BeTrue();
        SlotBookingEligibility.IsCompatibleForManualSelection("subscription", "car4", isMonthly: true).Should().BeTrue();
        SlotBookingEligibility.IsCompatibleForManualSelection("subscription_only", "car4", isMonthly: false).Should().BeFalse();
        SlotBookingEligibility.IsCompatibleForManualSelection("electric", "ev").Should().BeTrue();
        SlotBookingEligibility.IsCompatibleForManualSelection("accessible", "disabled").Should().BeTrue();
        SlotBookingEligibility.IsCompatibleForManualSelection("disabled", "car4").Should().BeFalse();

        SlotBookingEligibility.IsCompatibleForAutoAssign(null, "car4").Should().BeTrue();
        SlotBookingEligibility.IsCompatibleForAutoAssign("vip", null).Should().BeFalse();
        SlotBookingEligibility.IsCompatibleForAutoAssign("vip", "car4").Should().BeFalse();
        SlotBookingEligibility.IsCompatibleForAutoAssign("vip", "vip").Should().BeTrue();

        SlotBookingEligibility.AutoAssignPriority(null, "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("ev", "ev").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("electric", "ev").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("", "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("standard", "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("car", "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("car4", "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("car4to7", "ev").Should().Be(1);
        SlotBookingEligibility.AutoAssignPriority("vip", "ev").Should().Be(2);

        SlotBookingEligibility.AutoAssignPriority(null, "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("", "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("standard", "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("car", "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("car4", "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("car4to7", "car4").Should().Be(0);
        SlotBookingEligibility.AutoAssignPriority("vip", "car4").Should().Be(1);
    }
}
