using SmartParking.Vehicle.Application.Helpers;

namespace SmartParking.Vehicle.Tests;

public class LicensePlateHelperTests
{
    [Theory]
    [InlineData("51H-123.45", true)]
    [InlineData("51K-889.92", true)]
    [InlineData("30A-999.99", true)]
    [InlineData("59-X1 123.45", false)] // motorbike plate: the system supports cars only (OR-LOT-10)
    [InlineData("51H12345", true)]
    [InlineData("", false)]
    [InlineData("invalid", false)]
    [InlineData("12345", false)]
    [InlineData("ABC-DEF", false)]
    public void IsValid_ShouldReturnExpectedResult(string plate, bool expected)
    {
        var result = LicensePlateHelper.IsValid(plate);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("51H-123.45", "51H12345")]
    [InlineData(" 51k-889.92 ", "51K88992")]
    [InlineData("59-X1 123.45", "59X112345")]
    public void Normalize_ShouldRemovePunctuationAndUppercase(string plate, string expected)
    {
        var result = LicensePlateHelper.Normalize(plate);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("51H-123.45", "veh-51h-12345")]
    [InlineData("51K-889.92", "veh-51k-88992")]
    [InlineData("51H", "veh-51h")]
    [InlineData("ABCDEFG", "veh-abcdefg")]
    public void GenerateVehicleCode_ShouldGenerateValidCode(string plate, string expected)
    {
        var result = LicensePlateHelper.GenerateVehicleCode(plate);
        result.Should().Be(expected);
    }

    [Theory]
    [InlineData("51H12345", "51H-123.45")]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    [InlineData("invalid-plate", "INVALID-PLATE")]
    public void Format_ShouldFormatOrReturnTrimmed(string? plate, string expected)
    {
        var result = LicensePlateHelper.Format(plate);
        result.Should().Be(expected);
    }
}

