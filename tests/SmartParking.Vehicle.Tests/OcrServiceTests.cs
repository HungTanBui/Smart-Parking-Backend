using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Vehicle.Infrastructure.Services;

namespace SmartParking.Vehicle.Tests;

public class OcrServiceTests
{
    [Fact]
    public async Task ExtractCertificateAsync_WithHintsInFilenameOrBytes_ShouldExtractCorrectDetails()
    {
        // Arrange
        var ocrService = new OcrService(NullLogger<OcrService>.Instance);
        var fakeImageContent = "SO DANG KY GIAY CHUNG NHAN BIEN SO: 51K-889.92 NHAN HIEU: VinFast SO LOAI: VF 7 MAU SON: Trắng Ngọc Trai";
        var bytes = Encoding.UTF8.GetBytes(fakeImageContent);

        // Act
        var result = await ocrService.ExtractCertificateAsync(bytes, "certificate_51k88992.png");

        // Assert
        result.Should().NotBeNull();
        result!.LicensePlate.Should().Be("51K-889.92");
        result.VehicleBrand.Should().Be("VinFast");
        result.VehicleModel.Should().Be("VF 7");
        result.VehicleColor.Should().Be("Trắng Ngọc Trai");
    }

    [Fact]
    public async Task ExtractCertificateAsync_WithNothingReadable_ShouldReturnNull_NoMadeUpData()
    {
        // Arrange
        var ocrService = new OcrService(NullLogger<OcrService>.Instance);
        var bytes = new byte[100];

        // Act
        var result = await ocrService.ExtractCertificateAsync(bytes, "cavet.jpg");

        // Assert: no default plate / brand is invented any more
        result.Should().BeNull();
    }

    [Fact]
    public async Task ExtractCertificateAsync_BrandWithoutModel_DoesNotGuessModelOrColor()
    {
        var ocrService = new OcrService(NullLogger<OcrService>.Instance);
        var bytes = Encoding.UTF8.GetBytes("BIEN SO: 30G-555.66 NHAN HIEU: Toyota");

        var result = await ocrService.ExtractCertificateAsync(bytes, "cavet.jpg");

        result.Should().NotBeNull();
        result!.LicensePlate.Should().Be("30G-555.66");
        result.VehicleBrand.Should().Be("Toyota");
        result.VehicleModel.Should().BeNull();
        result.VehicleColor.Should().BeNull();
    }
}
