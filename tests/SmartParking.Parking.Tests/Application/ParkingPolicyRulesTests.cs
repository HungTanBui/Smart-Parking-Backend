using FluentAssertions;
using SmartParking.Parking.Application.Features.ParkingPolicies.Common;

namespace SmartParking.Parking.Tests.Application;

/// <summary>
/// Tests for <see cref="ParkingPolicyRules"/>.
/// </summary>
public class ParkingPolicyRulesTests
{
    /// <summary>
    /// Verifies <see cref="ParkingPolicyRules.HasNoControlCharacters"/> treats <c>null</c> as valid.
    /// </summary>
    [Fact]
    public void ParkingPolicyRules_HasNoControlCharacters_TreatsNullAsValid()
    {
        ParkingPolicyRules.HasNoControlCharacters(null).Should().BeTrue();
        ParkingPolicyRules.HasNoControlCharacters("line one\nline two\ttabbed").Should().BeTrue();
    }
}
