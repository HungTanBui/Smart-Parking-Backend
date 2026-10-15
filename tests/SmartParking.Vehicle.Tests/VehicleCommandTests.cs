using Moq;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.AddVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.EditVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.RemoveVehicle;
using SmartParking.Vehicle.Application.Features.Vehicles.Queries.GetMyVehicles;
using SmartParking.Vehicle.Domain.Constants;
using SmartParking.Vehicle.Domain.Enums;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Tests;

public class VehicleCommandTests
{
    private readonly Mock<IVehicleRepository> _repoMock = new();

    [Fact]
    public async Task AddVehicle_WhenPlateIsValidAndNotDuplicate_ShouldSucceed()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var handler = new AddVehicleHandler(_repoMock.Object);
        var command = new AddVehicleCommand(
            userId,
            "51K-889.92",
            "ev",
            "VinFast",
            "VF 7",
            "Xe cá nhân",
            "Xanh Deep Ocean",
            true);

        _repoMock.Setup(r => r.ExistsActiveLicensePlateAsync("51K88992", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.LicensePlate.Should().Be("51K-889.92");
        result.VehicleBrand.Should().Be("VinFast");
        result.VehicleModel.Should().Be("VF 7");
        result.VehicleColor.Should().Be("Xanh Deep Ocean");
        result.EngineType.Should().Be("ev");
        result.AutoPayment.Should().BeTrue();

        _repoMock.Verify(r => r.AddAsync(It.IsAny<Domain.Entities.Vehicle>(), It.IsAny<CancellationToken>()), Times.Once);
        _repoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddVehicle_WhenPlateAlreadyExists_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var handler = new AddVehicleHandler(_repoMock.Object);
        var command = new AddVehicleCommand(
            userId,
            "51K-889.92",
            "ev",
            "VinFast",
            "VF 7",
            "Xe cá nhân",
            "Xanh Deep Ocean");

        _repoMock.Setup(r => r.ExistsActiveLicensePlateAsync("51K88992", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        var act = async () => await handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Biển số xe không đúng định dạng quy định hoặc đã tồn tại.");
    }

    [Fact]
    public async Task EditVehicle_WhenVehicleExistsAndUserIsOwner_ShouldUpdateDetails()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var vehicle = Domain.Entities.Vehicle.Create(
            userId,
            "51H-123.45",
            "51H12345",
            "veh-51h-12345",
            EngineTypes.EV,
            "VinFast",
            "VF 8",
            "Xe ban đầu",
            "Đen Obsidian");

        _repoMock.Setup(r => r.GetByIdOrCodeAsync("veh-51h-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        var handler = new EditVehicleHandler(_repoMock.Object);
        var command = new EditVehicleCommand(
            userId,
            "veh-51h-12345",
            "Xe đi du lịch",
            "Trắng Ngọc Trai",
            "hybrid");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.CustomName.Should().Be("Xe đi du lịch");
        result.VehicleColor.Should().Be("Trắng Ngọc Trai");
        result.EngineType.Should().Be("hybrid");

        _repoMock.Verify(r => r.Update(vehicle), Times.Once);
        _repoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task EditVehicle_WhenUserIsNotOwner_ShouldThrowUnauthorizedAccessException()
    {
        // Arrange
        var ownerId = Guid.NewGuid();
        var attackerId = Guid.NewGuid();
        var vehicle = Domain.Entities.Vehicle.Create(
            ownerId,
            "51H-123.45",
            "51H12345",
            "veh-51h-12345",
            EngineTypes.EV,
            "VinFast",
            "VF 8");

        _repoMock.Setup(r => r.GetByIdOrCodeAsync("veh-51h-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        var handler = new EditVehicleHandler(_repoMock.Object);
        var command = new EditVehicleCommand(attackerId, "veh-51h-12345", "Tên mới", "Trắng", "ev");

        // Act
        var act = async () => await handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task RemoveVehicle_WhenUserIsOwner_ShouldDeactivateVehicle()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var vehicle = Domain.Entities.Vehicle.Create(
            userId,
            "51H-123.45",
            "51H12345",
            "veh-51h-12345",
            EngineTypes.EV,
            "VinFast",
            "VF 8");

        _repoMock.Setup(r => r.GetByIdOrCodeAsync("veh-51h-12345", It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        var handler = new RemoveVehicleHandler(_repoMock.Object);
        var command = new RemoveVehicleCommand(userId, "veh-51h-12345");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().BeTrue();
        vehicle.IsActive.Should().BeFalse();
        vehicle.DeletedAt.Should().NotBeNull();

        _repoMock.Verify(r => r.Update(vehicle), Times.Once);
        _repoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetMyVehicles_ShouldReturnUserVehicles()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var vehicles = new List<Domain.Entities.Vehicle>
        {
            Domain.Entities.Vehicle.Create(userId, "51H-123.45", "51H12345", "veh-51h-12345", EngineTypes.EV, "VinFast", "VF 8", "Xe gia đình", "Đen Obsidian"),
            Domain.Entities.Vehicle.Create(userId, "51K-928.11", "51K92811", "veh-51k-92811", EngineTypes.GasOil, "Mazda", "CX-5", "Xe đi làm", "Đỏ Soul Red")
        };

        _repoMock.Setup(r => r.GetActiveVehiclesByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicles);

        var handler = new GetMyVehiclesHandler(_repoMock.Object);

        // Act
        var result = await handler.Handle(new GetMyVehiclesQuery(userId), CancellationToken.None);

        // Assert
        result.Should().HaveCount(2);
        result[0].VehicleId.Should().Be("veh-51h-12345");
        result[0].LicensePlate.Should().Be("51H-123.45");
        result[1].VehicleId.Should().Be("veh-51k-92811");
        result[1].LicensePlate.Should().Be("51K-928.11");
    }
}
