using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Images;
using SmartParking.Vehicle.Application.Common.Settings;
using SmartParking.Vehicle.Application.Common.Validation;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.RemoveVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.UploadVehicleImage;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Enums;
using SmartParking.Vehicle.Domain.Interfaces;
using VehicleEntity = SmartParking.Vehicle.Domain.Entities.Vehicle;

namespace SmartParking.Vehicle.Tests;

/// <summary>
/// Unit tests for handler edge cases in the Vehicle service.
/// </summary>
public class HandlerEdgeCasesTests
{
    private readonly Mock<IVehicleRepository> _vehicleRepositoryMock = new();
    private readonly Mock<IVehicleUsageChecker> _usageCheckerMock = new();
    private readonly Mock<IVehicleImageStorage> _imageStorageMock = new();
    private readonly VehicleAccess _vehicleAccess;
    private readonly RemoveVehicleHandler _removeHandler;

    /// <summary>
    /// Initializes test dependencies and handlers under test.
    /// </summary>
    public HandlerEdgeCasesTests()
    {
        _vehicleAccess = new VehicleAccess(_vehicleRepositoryMock.Object);
        _removeHandler = new RemoveVehicleHandler(
            _vehicleRepositoryMock.Object,
            _vehicleAccess,
            _usageCheckerMock.Object,
            _imageStorageMock.Object);
    }

    /// <summary>
    /// Tests that RemoveVehicle throws ConflictException when the vehicle is currently in use.
    /// </summary>
    [Fact]
    public async Task RemoveVehicle_WhenVehicleInUse_ShouldThrowConflictException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var vehicle = VehicleEntity.Create(userId, "51K-882.99", "51K88299", "veh-1");

        _vehicleRepositoryMock
            .Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _usageCheckerMock
            .Setup(u => u.IsInUseAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var command = new RemoveVehicleCommand(userId, vehicle.Id);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<ConflictException>(() => _removeHandler.Handle(command, CancellationToken.None));
        ex.Message.Should().Be(VehicleMessages.VehicleInUse);
    }

    /// <summary>
    /// Tests that RemoveVehicle deletes image from storage when configured and vehicle has image.
    /// </summary>
    [Fact]
    public async Task RemoveVehicle_WhenVehicleHasImageAndStorageConfigured_ShouldDeleteImage()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var vehicle = VehicleEntity.Create(userId, "51K-882.99", "51K88299", "veh-1");
        vehicle.SetImage("vehicles/test/image.jpg");

        _vehicleRepositoryMock
            .Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _usageCheckerMock
            .Setup(u => u.IsInUseAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _imageStorageMock.Setup(s => s.IsConfigured).Returns(true);

        var command = new RemoveVehicleCommand(userId, vehicle.Id);

        // Act
        var result = await _removeHandler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().BeTrue();
        vehicle.IsActive.Should().BeFalse();
        vehicle.HasImage.Should().BeFalse();

        _imageStorageMock.Verify(s => s.DeleteAsync("vehicles/test/image.jpg", It.IsAny<CancellationToken>()), Times.Once);
        _vehicleRepositoryMock.Verify(r => r.Update(vehicle), Times.Once);
        _vehicleRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Tests that RemoveVehicle succeeds without calling storage when vehicle has no image.
    /// </summary>
    [Fact]
    public async Task RemoveVehicle_WhenVehicleHasNoImage_ShouldSucceedWithoutCallingStorage()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var vehicle = VehicleEntity.Create(userId, "51K-882.99", "51K88299", "veh-1");

        _vehicleRepositoryMock
            .Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _usageCheckerMock
            .Setup(u => u.IsInUseAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        _imageStorageMock.Setup(s => s.IsConfigured).Returns(true);

        var command = new RemoveVehicleCommand(userId, vehicle.Id);

        // Act
        var result = await _removeHandler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().BeTrue();
        vehicle.IsActive.Should().BeFalse();

        _imageStorageMock.Verify(s => s.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _vehicleRepositoryMock.Verify(r => r.Update(vehicle), Times.Once);
        _vehicleRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddVehicle_WhenPlateInvalid_ShouldThrowBusinessRuleException()
    {
        var handler = new AddVehicleHandler(_vehicleRepositoryMock.Object, new VehicleSettings());
        var command = new AddVehicleCommand(Guid.NewGuid(), "INVALID", "Gasoline", "Honda", "Civic", null, "White", false, "Car");

        var act = () => handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage(VehicleMessages.PlateInvalid);
    }

    [Fact]
    public async Task AddVehicle_WhenVehicleTypeUnsupported_ShouldThrowBusinessRuleException()
    {
        var handler = new AddVehicleHandler(_vehicleRepositoryMock.Object, new VehicleSettings());
        var command = new AddVehicleCommand(Guid.NewGuid(), "51K-882.99", "Gasoline", "Honda", "Civic", null, "White", false, "Motorbike");

        var act = () => handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage(VehicleMessages.VehicleTypeUnsupported);
    }

    [Fact]
    public async Task AddVehicle_WhenDuplicatePlateRaceOccurs_ShouldMapToConflictException()
    {
        var userId = Guid.NewGuid();
        var handler = new AddVehicleHandler(_vehicleRepositoryMock.Object, new VehicleSettings());
        var command = new AddVehicleCommand(userId, "51K-882.99", "Gasoline", "Honda", "Civic", null, "White", false, "1");

        _vehicleRepositoryMock
            .SetupSequence(r => r.GetByNormalizedLicensePlateAsync("51K88299", It.IsAny<CancellationToken>()))
            .ReturnsAsync((VehicleEntity?)null)
            .ReturnsAsync(VehicleEntity.Create(userId, "51K-882.99", "51K88299", "veh-race"));

        _vehicleRepositoryMock
            .Setup(r => r.CountActiveVehiclesByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        _vehicleRepositoryMock
            .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DuplicatePlateNumberException(new Exception("dup")));

        var act = () => handler.Handle(command, CancellationToken.None);
        await act.Should().ThrowAsync<ConflictException>().WithMessage(VehicleMessages.PlateAlreadyRegisteredByYou);
    }

    [Fact]
    public async Task EditVehicle_WhenPlateInvalidOrTypeUnsupportedOrRaceOccurs_ShouldThrowExpectedExceptions()
    {
        var userId = Guid.NewGuid();
        var vehicle = VehicleEntity.Create(userId, "51K-882.99", "51K88299", "veh-1");
        _vehicleRepositoryMock
            .Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        var handler = new EditVehicleHandler(_vehicleRepositoryMock.Object, _vehicleAccess);

        var invalidPlateCmd = new EditVehicleCommand(userId, vehicle.Id, "BAD", "Car", "Gasoline", "Honda", "Civic", null, "White", false);
        await Assert.ThrowsAsync<BusinessRuleException>(() => handler.Handle(invalidPlateCmd, CancellationToken.None));

        var invalidTypeCmd = new EditVehicleCommand(userId, vehicle.Id, "51K-882.99", "Truck", "Gasoline", "Honda", "Civic", null, "White", false);
        await Assert.ThrowsAsync<BusinessRuleException>(() => handler.Handle(invalidTypeCmd, CancellationToken.None));

        _vehicleRepositoryMock
            .Setup(r => r.GetByNormalizedLicensePlateAsync("51K88299", It.IsAny<CancellationToken>()))
            .ReturnsAsync((VehicleEntity?)null);
        _vehicleRepositoryMock
            .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DuplicatePlateNumberException(new Exception("dup")));

        var validCmd = new EditVehicleCommand(userId, vehicle.Id, "51K-882.99", "Car", "Gasoline", "Honda", "Civic", null, "White", false);
        var ex = await Assert.ThrowsAsync<ConflictException>(() => handler.Handle(validCmd, CancellationToken.None));
        ex.Message.Should().Be(VehicleMessages.PlateRegisteredByAnotherAccount);
    }

    [Fact]
    public async Task UploadVehicleImage_WhenSaveChangesFails_ShouldDeleteUploadedImageAndRethrow()
    {
        var userId = Guid.NewGuid();
        var vehicle = VehicleEntity.Create(userId, "51K-882.99", "51K88299", "veh-1");
        _vehicleRepositoryMock
            .Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        _imageStorageMock.Setup(s => s.IsConfigured).Returns(true);
        _imageStorageMock
            .Setup(s => s.UploadAsync(vehicle.Id, It.IsAny<byte[]>(), It.IsAny<ImageFormat>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("vehicles/new-upload.png");

        _vehicleRepositoryMock
            .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("DB error"));

        var handler = new UploadVehicleImageHandler(_vehicleRepositoryMock.Object, _vehicleAccess, _imageStorageMock.Object);
        var pngHeader = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        var cmd = new UploadVehicleImageCommand(userId, vehicle.Id, pngHeader);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(cmd, CancellationToken.None));
        _imageStorageMock.Verify(s => s.DeleteAsync("vehicles/new-upload.png", CancellationToken.None), Times.Once);
    }

    /// <summary>Verifies deactivated vehicles are rejected by GetViewableAsync/GetManageableAsync and tests ImageFormatDetector/VehicleTypeParser.</summary>
    [Fact]
    public async Task VehicleAccess_ImageFormatDetector_And_LicensePlate_EdgeBranches_ShouldWorkCorrectly()
    {
        var userId = Guid.NewGuid();
        var vehicle = VehicleEntity.Create(userId, "51K-882.99", "51K88299", "veh-1");
        vehicle.Deactivate();
        _vehicleRepositoryMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>())).ReturnsAsync(vehicle);

        await Assert.ThrowsAsync<NotFoundException>(() => _vehicleAccess.GetViewableAsync(vehicle.Id, userId, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => _vehicleAccess.GetManageableAsync(vehicle.Id, userId, CancellationToken.None));
        VehicleAccess.GetAccessRole(vehicle, userId).Should().Be(VehicleAccessRoles.Owner);

        ImageFormatDetector.ToContentType(ImageFormat.Jpeg).Should().Be("image/jpeg");
        ImageFormatDetector.ToContentType(ImageFormat.Png).Should().Be("image/png");
        ImageFormatDetector.ToContentType(ImageFormat.Unknown).Should().Be("application/octet-stream");

        ImageFormatDetector.ToExtension(ImageFormat.Jpeg).Should().Be("jpg");
        ImageFormatDetector.ToExtension(ImageFormat.Png).Should().Be("png");
        ImageFormatDetector.ToExtension(ImageFormat.Unknown).Should().Be("bin");

        VehicleTypeParser.TryParseSupported("1", out var parsedType).Should().BeTrue();
        parsedType.Should().Be(VehicleType.Car);
    }

    [Fact]
    public async Task GrpcVehicleUsageChecker_ShouldQuerySessionAndBookingClients()
    {
        var userId = Guid.NewGuid();
        var vehicle = VehicleEntity.Create(userId, "51K-882.99", "51K88299", "veh-1");
        _vehicleRepositoryMock
            .Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        var sessionClientMock = new Mock<SmartParking.Shared.Grpc.Session.SessionGrpc.SessionGrpcClient>();
        var bookingClientMock = new Mock<SmartParking.Shared.Grpc.Booking.BookingGrpc.BookingGrpcClient>();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger<SmartParking.Vehicle.Infrastructure.Usage.GrpcVehicleUsageChecker>.Instance;

        var checker = new SmartParking.Vehicle.Infrastructure.Usage.GrpcVehicleUsageChecker(
            _vehicleRepositoryMock.Object,
            sessionClientMock.Object,
            bookingClientMock.Object,
            logger);

        // Missing vehicle returns false without gRPC calls
        var missingResult = await checker.IsInUseAsync(Guid.NewGuid(), CancellationToken.None);
        missingResult.Should().BeFalse();

        // Active session returns true
        sessionClientMock
            .Setup(c => c.HasActiveSessionByPlateAsync(
                It.Is<SmartParking.Shared.Grpc.Session.HasActiveSessionByPlateRequest>(r => r.PlateNumber == "51K-882.99"),
                null,
                null,
                It.IsAny<CancellationToken>()))
            .Returns(new Grpc.Core.AsyncUnaryCall<SmartParking.Shared.Grpc.Session.HasActiveSessionByPlateResponse>(
                Task.FromResult(new SmartParking.Shared.Grpc.Session.HasActiveSessionByPlateResponse { HasActiveSession = true }),
                Task.FromResult(new Grpc.Core.Metadata()),
                () => Grpc.Core.Status.DefaultSuccess,
                () => new Grpc.Core.Metadata(),
                () => { }));

        (await checker.IsInUseAsync(vehicle.Id, CancellationToken.None)).Should().BeTrue();
    }
}
