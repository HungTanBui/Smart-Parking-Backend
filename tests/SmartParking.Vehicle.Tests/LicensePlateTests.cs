using SmartParking.Vehicle.Domain.ValueObjects;

namespace SmartParking.Vehicle.Tests;

/// <summary>Unit tests for license plate normalization and validation (BR-VEH-02, LC-04).</summary>
public class LicensePlateTests
{
    [Theory]
    [InlineData("51H-123.45", "51H12345", "51H-123.45")]
    [InlineData("51h 12345", "51H12345", "51H-123.45")]
    [InlineData("  51H-123.45  ", "51H12345", "51H-123.45")]
    [InlineData("30A-1234", "30A1234", "30A-1234")]
    [InlineData("30a1234", "30A1234", "30A-1234")]
    [InlineData("51LD-123.45", "51LD12345", "51LD-123.45")]
    [InlineData("51H\n123.45", "51H12345", "51H-123.45")]       // two-line car plate == one-line
    [InlineData("51H\r\n123.45", "51H12345", "51H-123.45")]
    [InlineData("11A-000.01", "11A00001", "11A-000.01")]
    [InlineData("99Z-999.99", "99Z99999", "99Z-999.99")]
    public void TryCreate_ValidPlates_AreNormalizedAndDisplayed(string input, string expectedValue, string expectedDisplay)
    {
        var ok = LicensePlate.TryCreate(input, out var plate);

        Assert.True(ok);
        Assert.Equal(expectedValue, plate!.Value);
        Assert.Equal(expectedDisplay, plate.Display);
    }

    [Fact]
    public void OneLineAndTwoLinePlates_NormalizeToSameValue()
    {
        Assert.Equal(LicensePlate.Normalize("51H-123.45"), LicensePlate.Normalize("51H\n123.45"));
        Assert.Equal(LicensePlate.Normalize("51H-123.45"), LicensePlate.Normalize("51h 123 45"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n")]
    [InlineData("10A-123.45")]      // province code below 11
    [InlineData("00A-1234")]
    [InlineData("5H-123.45")]       // province must have 2 digits
    [InlineData("51-12345")]        // missing series
    [InlineData("51ABC-12345")]     // series too long
    [InlineData("51H-123")]         // too few digits
    [InlineData("51H-1234567")]     // too many digits
    [InlineData("51H-123.45.678")]  // too long
    [InlineData("51H@123.45")]      // invalid character
    [InlineData("51H_12345")]
    [InlineData("51Đ-123.45")]      // non A-Z letter
    [InlineData("NG-123.45")]       // diplomatic plates are out of scope
    [InlineData("51H1\n123.45")]    // motorbike plates (digit in series): cars only for now
    [InlineData("59-X1 123.45")]
    [InlineData("80NG-123.45")]
    [InlineData("41NN-123.45")]
    [InlineData("80QT-1234")]
    [InlineData("ABCDEFGH")]
    public void TryCreate_InvalidPlates_AreRejected(string? input)
    {
        Assert.False(LicensePlate.TryCreate(input, out var plate));
        Assert.Null(plate);
    }

    [Fact]
    public void FromNormalized_RebuildsDisplay()
    {
        Assert.Equal("51H-123.45", LicensePlate.FromNormalized("51H12345").Display);
        Assert.Equal("30A-1234", LicensePlate.FromNormalized("30A1234").Display);
    }
}
