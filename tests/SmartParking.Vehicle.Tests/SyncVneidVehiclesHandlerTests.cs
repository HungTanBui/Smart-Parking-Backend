using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Vehicle.Application.Common.Exceptions;
using SmartParking.Vehicle.Application.Common.Settings;
using SmartParking.Vehicle.Application.Features.Vehicles.Commands.SyncVneidVehicles;
using SmartParking.Vehicle.Domain.Interfaces;

namespace SmartParking.Vehicle.Tests;

public class SyncVneidVehiclesHandlerTests
{
    private readonly Mock<IVehicleRepository> _repoMock = new();
    private readonly List<Domain.Entities.Vehicle> _added = [];
    private readonly Guid _userId = Guid.NewGuid();

    public SyncVneidVehiclesHandlerTests()
    {
        _repoMock.Setup(r => r.AddAsync(It.IsAny<Domain.Entities.Vehicle>(), It.IsAny<CancellationToken>()))
                 .Callback<Domain.Entities.Vehicle, CancellationToken>((v, _) => _added.Add(v));
    }

    private SyncVneidVehiclesHandler Handler(int maxVehicles = 10) =>
        new(_repoMock.Object, new VehicleSettings { MaxVehiclesPerUser = maxVehicles }, NullLogger<SyncVneidVehiclesHandler>.Instance);

    private static VneidVehicleInput Car(string plate) => new(plate, "Car", "ev", "VinFast", "VF 8", "Trắng");

    private void PlateOwnedBy(string normalized, Guid owner) =>
        _repoMock.Setup(r => r.GetByNormalizedLicensePlateAsync(normalized, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(Domain.Entities.Vehicle.Create(owner, normalized, normalized, "veh-" + normalized));

    private Task<IReadOnlyList<VneidVehicleSyncResult>> Sync(params VneidVehicleInput[] vehicles) =>
        Handler().Handle(new SyncVneidVehiclesCommand(_userId, vehicles), CancellationToken.None);

    [Fact]
    public async Task NewPlate_ShouldBeAddedToTheUserWithVneidDetails()
    {
        // Act
        var results = await Sync(Car("51k 123.45"));

        // Assert
        results.Should().Equal(new VneidVehicleSyncResult("51K-123.45", VneidVehicleSyncOutcome.Added));
        _added.Should().ContainSingle();
        var vehicle = _added[0];
        vehicle.UserId.Should().Be(_userId);
        vehicle.NormalizedLicensePlate.Should().Be("51K12345");
        vehicle.VehicleBrand.Should().Be("VinFast");
        vehicle.EngineType.Should().Be("ev");
        vehicle.VehicleColor.Should().Be("Trắng");
    }

    [Fact]
    public async Task PlateTheUserAlreadyHas_ShouldBeSkipped_SoRepeatedLoginsAddNothing()
    {
        // Arrange
        PlateOwnedBy("51K12345", _userId);

        // Act
        var results = await Sync(Car("51K-123.45"));

        // Assert
        results.Single().Outcome.Should().Be(VneidVehicleSyncOutcome.AlreadyYours);
        _added.Should().BeEmpty();
        _repoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PlateOfAnotherAccount_ShouldNotBeAssignedOrTransferred()
    {
        // Arrange
        PlateOwnedBy("51K12345", Guid.NewGuid());

        // Act
        var results = await Sync(Car("51K-123.45"), Car("30A-888.88"));

        // Assert: the other plate is still added; the result carries no owner data
        results.Select(r => r.Outcome).Should().Equal(VneidVehicleSyncOutcome.OwnedByAnother, VneidVehicleSyncOutcome.Added);
        _added.Select(v => v.NormalizedLicensePlate).Should().Equal("30A88888");
    }

    [Fact]
    public async Task NoVehicles_ShouldDoNothing()
    {
        // Act
        var results = await Sync();

        // Assert
        results.Should().BeEmpty();
        _repoMock.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("59X1-234.56", "Motorbike")]
    [InlineData("not a plate", "Car")]
    public async Task MotorbikeOrBadPlate_ShouldBeUnsupported(string plate, string type)
    {
        // Act
        var results = await Sync(new VneidVehicleInput(plate, type, "gas/oil", "Honda", "Vision", "Đỏ"));

        // Assert
        results.Single().Outcome.Should().Be(VneidVehicleSyncOutcome.Unsupported);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task SamePlateTwiceInOneBatch_ShouldBeAddedOnce()
    {
        // Act
        var results = await Sync(Car("51K-123.45"), Car("51K12345"));

        // Assert
        results.Select(r => r.Outcome).Should().Equal(VneidVehicleSyncOutcome.Added, VneidVehicleSyncOutcome.AlreadyYours);
        _added.Should().ContainSingle();
    }

    [Fact]
    public async Task SamePlateOfAnotherAccountTwice_ShouldReportOwnedByAnotherBothTimes()
    {
        // Arrange
        PlateOwnedBy("51K12345", Guid.NewGuid());

        // Act
        var results = await Sync(Car("51K-123.45"), Car("51K12345"));

        // Assert
        results.Select(r => r.Outcome).Should().Equal(VneidVehicleSyncOutcome.OwnedByAnother, VneidVehicleSyncOutcome.OwnedByAnother);
    }

    [Fact]
    public async Task EmptyGrpcFields_ShouldBeStoredAsNull()
    {
        // Act
        await Sync(new VneidVehicleInput("51K-123.45", "Car", "", "", " ", ""));

        // Assert
        _added.Single().VehicleBrand.Should().BeNull();
        _added.Single().VehicleModel.Should().BeNull();
        _added.Single().VehicleColor.Should().BeNull();
    }

    [Fact]
    public async Task VehicleLimit_ShouldStopAddingButKeepReporting()
    {
        // Arrange: one slot left
        _repoMock.Setup(r => r.CountActiveVehiclesByUserIdAsync(_userId, It.IsAny<CancellationToken>())).ReturnsAsync(2);

        // Act
        var results = await Handler(maxVehicles: 3).Handle(
            new SyncVneidVehiclesCommand(_userId, [Car("51K-123.45"), Car("30A-888.88")]), CancellationToken.None);

        // Assert
        results.Select(r => r.Outcome).Should().Equal(VneidVehicleSyncOutcome.Added, VneidVehicleSyncOutcome.LimitReached);
        _added.Should().ContainSingle();
    }

    [Fact]
    public async Task LostRaceForAPlate_ShouldReportTheWinnerAndGoOn()
    {
        // Arrange: another account inserts the plate between the check and the save
        var calls = 0;
        _repoMock.Setup(r => r.GetByNormalizedLicensePlateAsync("51K12345", It.IsAny<CancellationToken>()))
                 .ReturnsAsync(() => calls++ == 0 ? null : Domain.Entities.Vehicle.Create(Guid.NewGuid(), "51K-123.45", "51K12345", "veh-51k-12345"));
        _repoMock.SetupSequence(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                 .ThrowsAsync(new DuplicatePlateNumberException(new Exception("unique index")))
                 .ReturnsAsync(1);

        // Act
        var results = await Sync(Car("51K-123.45"), Car("30A-888.88"));

        // Assert
        results.Select(r => r.Outcome).Should().Equal(VneidVehicleSyncOutcome.OwnedByAnother, VneidVehicleSyncOutcome.Added);
    }
}
