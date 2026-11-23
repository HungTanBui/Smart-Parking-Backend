using SmartParking.Vehicle.Domain.Constants;

namespace SmartParking.Vehicle.Tests;

/// <summary>
/// Functional unit tests for <see cref="EngineTypes"/> normalization logic.
/// </summary>
public class VehicleDomainTests
{
    /// <summary>
    /// Tests that EngineTypes.Normalize correctly maps synonyms to standard engine types.
    /// </summary>
    [Theory]
    [InlineData("ev", EngineTypes.EV)]
    [InlineData("electric", EngineTypes.EV)]
    [InlineData("hybrid", EngineTypes.Hybrid)]
    [InlineData("gas/oil", EngineTypes.GasOil)]
    [InlineData("gas", EngineTypes.GasOil)]
    [InlineData("oil", EngineTypes.GasOil)]
    [InlineData("gasoline", EngineTypes.GasOil)]
    [InlineData("petrol", EngineTypes.GasOil)]
    [InlineData("diesel", EngineTypes.GasOil)]
    [InlineData(null, EngineTypes.GasOil)]
    [InlineData("", EngineTypes.GasOil)]
    [InlineData("hydrogen", "hydrogen")]
    public void EngineTypes_Normalize_MapsSynonymsCorrectly(string? input, string expected)
    {
        EngineTypes.Normalize(input).Should().Be(expected);
    }

    /// <summary>
    /// Verifies that both pure EV and Hybrid engine types can use EV charging bays, while gas-only cannot.
    /// </summary>
    /// <param name="engineType">Input engine type string.</param>
    /// <param name="expected">Expected EV slot eligibility.</param>
    [Theory]
    [InlineData("ev", true)]
    [InlineData("electric", true)]
    [InlineData("hybrid", true)]
    [InlineData("HYBRID", true)]
    [InlineData("gas/oil", false)]
    [InlineData("gas", false)]
    [InlineData("diesel", false)]
    [InlineData(null, false)]
    public void EngineTypes_SupportsEvSlot_AllowsEvAndHybridOnly(string? engineType, bool expected)
    {
        EngineTypes.SupportsEvSlot(engineType).Should().Be(expected);
    }
}
