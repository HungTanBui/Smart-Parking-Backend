using Moq;
using SmartParking.Vehicle.Application.DTOs;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.OcrCertificate;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Entities;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Tests;

public class VehicleValidatorAndHandlerTests
{
    [Fact]
    public void AddVehicleCommandValidator_WhenValid_ShouldNotHaveValidationError()
    {
        var validator = new AddVehicleCommandValidator();
        var command = new AddVehicleCommand(
            Guid.NewGuid(),
            "51K-889.92",
            "ev",
            "VinFast",
            "VF 7",
            "Xe cá nhân",
            "Xanh",
            true);

        var result = validator.Validate(command);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("INVALID-PLATE")]
    public void AddVehicleCommandValidator_WhenInvalidPlate_ShouldHaveValidationError(string plate)
    {
        var validator = new AddVehicleCommandValidator();
        var command = new AddVehicleCommand(
            Guid.NewGuid(),
            plate,
            "ev",
            "VinFast",
            "VF 7",
            "Xe cá nhân",
            "Xanh");

        var result = validator.Validate(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "LicensePlate");
    }

    [Fact]
    public void AddVehicleCommandValidator_WhenCustomNameExceedsLength_ShouldHaveValidationError()
    {
        var validator = new AddVehicleCommandValidator();
        var command = new AddVehicleCommand(
            Guid.NewGuid(),
            "51K-889.92",
            "ev",
            "VinFast",
            "VF 7",
            new string('A', 101),
            "Xanh");

        var result = validator.Validate(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "CustomName");
    }

    [Fact]
    public void EditVehicleCommandValidator_WhenValid_ShouldPass()
    {
        var validator = new EditVehicleCommandValidator();
        var command = new EditVehicleCommand(Guid.NewGuid(), "veh-123", "Tên mới", "Trắng", "ev");

        var result = validator.Validate(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void EditVehicleCommandValidator_WhenInvalid_ShouldFail()
    {
        var validator = new EditVehicleCommandValidator();
        var command = new EditVehicleCommand(Guid.Empty, "", "Tên mới", "Trắng", "rocket");

        var result = validator.Validate(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "VehicleId");
    }

    [Fact]
    public void OcrCertificateCommandValidator_WhenValid_ShouldPass()
    {
        var validator = new OcrCertificateCommandValidator();
        var command = new OcrCertificateCommand(Guid.NewGuid(), new byte[] { 1, 2, 3 }, "cert.jpg", "image/jpeg");

        var result = validator.Validate(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void OcrCertificateCommandValidator_WhenEmpty_ShouldFail()
    {
        var validator = new OcrCertificateCommandValidator();
        var command = new OcrCertificateCommand(Guid.Empty, Array.Empty<byte>(), "", null);

        var result = validator.Validate(command);

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task OcrCertificateHandler_WhenOcrSucceeds_ShouldReturnOcrResultAndSaveCert()
    {
        var ocrMock = new Mock<IOcrService>();
        var certRepoMock = new Mock<IVehicleCertificateRepository>();
        var handler = new OcrCertificateHandler(ocrMock.Object, certRepoMock.Object);

        var userId = Guid.NewGuid();
        var fileBytes = new byte[] { 1, 2, 3, 4 };
        var fileName = "cavet.jpg";
        var ocrResult = new OcrVehicleResult(
            "51K-123.45",
            "VinFast",
            "VF 8",
            "Đen",
            "ENG123",
            "CHA456",
            "RAW OCR TEXT");

        ocrMock.Setup(s => s.ExtractCertificateAsync(fileBytes, fileName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ocrResult);

        var result = await handler.Handle(new OcrCertificateCommand(userId, fileBytes, fileName, "image/jpeg"), CancellationToken.None);

        result.Should().NotBeNull();
        result.LicensePlate.Should().Be("51K-123.45");
        result.VehicleBrand.Should().Be("VinFast");
        certRepoMock.Verify(c => c.AddAsync(It.IsAny<VehicleRegistrationCertificate>(), It.IsAny<CancellationToken>()), Times.Once);
        certRepoMock.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
