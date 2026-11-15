using System.Text.RegularExpressions;
using SmartParking.Identity.Infrastructure.Authentication;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

public class VneidMockVehiclesTests
{
    private static readonly IReadOnlyList<string> IdNumbers = VneidMockProvider.Citizens.Select(c => c.IdNumber).ToList();
    private static readonly Regex CarPlate = new(@"^\d{2}[A-Z]-\d{3}\.\d{2}$");
    private static readonly Regex MotorbikePlate = new(@"^\d{2}[A-Z][1-9]-\d{3}\.\d{2}$");

    [Fact]
    public void EveryCitizen_ShouldHaveZeroToMaxVehicles_AndAtLeastOneHasNone()
    {
        var byCitizen = VneidMockProvider.VehiclesByIdNumber;

        byCitizen.Keys.Should().BeEquivalentTo(IdNumbers);
        byCitizen.Values.Should().OnlyContain(v => v.Count <= VneidMockVehicles.MaxVehiclesPerCitizen);
        byCitizen.Values.Should().Contain(v => v.Count == 0);
        byCitizen.Values.Should().Contain(v => v.Count > 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(VneidMockVehicles.DefaultSeed)]
    public void AnySeed_ShouldKeepAZeroVehicleCitizen_AndUniqueValidPlates(int seed)
    {
        var vehicles = VneidMockVehicles.Generate(IdNumbers, seed).Values.SelectMany(v => v).ToList();

        VneidMockVehicles.Generate(IdNumbers, seed).Values.Should().Contain(v => v.Count == 0);
        vehicles.Select(v => v.LicensePlate).Should().OnlyHaveUniqueItems();
        vehicles.Should().OnlyContain(v => v.VehicleType == "Car" ? CarPlate.IsMatch(v.LicensePlate) : MotorbikePlate.IsMatch(v.LicensePlate));
        vehicles.Select(v => v.EngineType).Should().OnlyContain(e => new[] { "gas/oil", "hybrid", "diesel", "ev" }.Contains(e));
    }

    [Fact]
    public void ManyCitizens_ShouldStillGetUniquePlates()
    {
        var ids = Enumerable.Range(0, 2000).Select(i => i.ToString("D12")).ToList();

        var plates = VneidMockVehicles.Generate(ids).Values.SelectMany(v => v).Select(v => v.LicensePlate).ToList();

        plates.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void SameSeed_ShouldGiveSameVehicles_DifferentSeed_ShouldNot()
    {
        var first = VneidMockVehicles.Generate(IdNumbers, 7);
        var again = VneidMockVehicles.Generate(IdNumbers, 7);
        var other = VneidMockVehicles.Generate(IdNumbers, 8);

        again.Should().BeEquivalentTo(first, o => o.WithStrictOrdering());
        other.Should().NotBeEquivalentTo(first);
    }

    [Fact]
    public void DefaultData_ShouldMixCarsMotorbikesAndElectric()
    {
        var vehicles = VneidMockProvider.VehiclesByIdNumber.Values.SelectMany(v => v).ToList();

        vehicles.Should().Contain(v => v.VehicleType == "Car");
        vehicles.Should().Contain(v => v.VehicleType == "Motorbike");
        vehicles.Should().Contain(v => v.EngineType == "ev");
    }

    [Fact]
    public void NoCitizens_ShouldGiveEmptyResult() =>
        VneidMockVehicles.Generate([]).Should().BeEmpty();
}
