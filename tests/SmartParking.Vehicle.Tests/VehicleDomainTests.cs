using FluentAssertions;
using SmartParking.Vehicle.Domain.Constants;
using Xunit;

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
    [InlineData("diesel", EngineTypes.Diesel)]
    [InlineData(null, EngineTypes.GasOil)]
    [InlineData("", EngineTypes.GasOil)]
    [InlineData("hydrogen", "hydrogen")]
    public void EngineTypes_Normalize_MapsSynonymsCorrectly(string? input, string expected)
    {
        EngineTypes.Normalize(input).Should().Be(expected);
    }
}
