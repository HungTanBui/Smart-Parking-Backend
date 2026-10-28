using FluentAssertions;
using Moq;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.RemoveVehicle;
using SmartParking.Vehicle.Application.Interfaces;
using SmartParking.Vehicle.Domain.Interfaces;
using VehicleEntity = SmartParking.Vehicle.Domain.Entities.Vehicle;
using Xunit;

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
}
