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
        result.LicensePlate.Should().Be("51K-889.92");
        result.VehicleBrand.Should().Be("VinFast");
        result.VehicleModel.Should().Be("VF 7");
        result.VehicleColor.Should().Be("Trắng Ngọc Trai");
    }

    [Fact]
    public async Task ExtractCertificateAsync_WithEmptyFile_ShouldFallbackGracefully()
    {
        // Arrange
        var ocrService = new OcrService(NullLogger<OcrService>.Instance);
        var bytes = new byte[100];

        // Act
        var result = await ocrService.ExtractCertificateAsync(bytes, "cavet.jpg");

        // Assert
        result.Should().NotBeNull();
        result.LicensePlate.Should().NotBeNullOrWhiteSpace();
        result.VehicleBrand.Should().NotBeNullOrWhiteSpace();
    }
}
