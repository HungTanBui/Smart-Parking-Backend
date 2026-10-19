using Moq;
using SmartParking.Vehicle.Application.Common.Access;
using SmartParking.Vehicle.Application.Common.Constants;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Settings;
using SmartParking.Vehicle.Application.Interfaces;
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
        var handler = new AddVehicleHandler(_repoMock.Object, new VehicleSettings());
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
    public async Task AddVehicle_WhenPlateAlreadyExists_ShouldThrowConflictException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var handler = new AddVehicleHandler(_repoMock.Object, new VehicleSettings());
        var command = new AddVehicleCommand(
            userId,
            "51K-889.92",
            "ev",
            "VinFast",
            "VF 7",
            "Xe cá nhân",
            "Xanh Deep Ocean");

        var otherUsersVehicle = Domain.Entities.Vehicle.Create(Guid.NewGuid(), "51K-889.92", "51K88992", "veh-51k-88992");
        _repoMock.Setup(r => r.GetByNormalizedLicensePlateAsync("51K88992", It.IsAny<CancellationToken>()))
            .ReturnsAsync(otherUsersVehicle);

        // Act
        var act = async () => await handler.Handle(command, CancellationToken.None);

        // Assert (409, distinct message for another account's plate)
        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage(VehicleMessages.PlateRegisteredByAnotherAccount);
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

        _repoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        var handler = new EditVehicleHandler(_repoMock.Object, new VehicleAccess(_repoMock.Object));
        var command = new EditVehicleCommand(
            userId,
            vehicle.Id,
            LicensePlate: "51H-123.45",
            VehicleType: "Car",
            EngineType: "hybrid",
            VehicleBrand: "VinFast",
            VehicleModel: "VF 8",
            CustomName: "Xe đi du lịch",
            VehicleColor: "Trắng Ngọc Trai");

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
    public async Task EditVehicle_WhenUserIsNotOwner_ShouldThrowNotFoundException()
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

        _repoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        var handler = new EditVehicleHandler(_repoMock.Object, new VehicleAccess(_repoMock.Object));
        var command = new EditVehicleCommand(attackerId, vehicle.Id, "51H-123.45", "Car", "ev", null, null, "Tên mới", "Trắng");

        // Act
        var act = async () => await handler.Handle(command, CancellationToken.None);

        // Assert (404: never reveal that another user's vehicle exists)
        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage(VehicleMessages.VehicleNotFound);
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

        _repoMock.Setup(r => r.GetByIdAsync(vehicle.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(vehicle);

        var handler = new RemoveVehicleHandler(_repoMock.Object, new VehicleAccess(_repoMock.Object), new Mock<IVehicleUsageChecker>().Object, new Mock<IVehicleImageStorage>().Object);
        var command = new RemoveVehicleCommand(userId, vehicle.Id);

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

        var handler = new GetMyVehiclesHandler(new VehicleAccess(_repoMock.Object));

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
