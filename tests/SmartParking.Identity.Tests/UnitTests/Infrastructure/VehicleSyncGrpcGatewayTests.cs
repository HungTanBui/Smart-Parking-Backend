using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Identity.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.Vehicle;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

public class VehicleSyncGrpcGatewayTests
{
    private readonly Mock<VehicleGrpc.VehicleGrpcClient> _clientMock = new();
    private readonly VehicleSyncGrpcGateway _gateway;
    private readonly Guid _userId = Guid.NewGuid();
    private static readonly IReadOnlyList<VneidVehicle> Cars =
    [
        new("51K-123.45", "Car", "ev", "VinFast", "VF 8", "Trắng"),
        new("30A-888.88", "Car", "gas/oil", "Toyota", "Vios", "Đen")
    ];

    public VehicleSyncGrpcGatewayTests()
    {
        _gateway = new VehicleSyncGrpcGateway(new Lazy<VehicleGrpc.VehicleGrpcClient>(() => _clientMock.Object), NullLogger<VehicleSyncGrpcGateway>.Instance, TimeProvider.System);
    }

    private static AsyncUnaryCall<SyncVneidVehiclesResponse> Call(Task<SyncVneidVehiclesResponse> response) =>
        new(response, Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    private void VehicleServiceAnswers(Task<SyncVneidVehiclesResponse> response, Action<SyncVneidVehiclesRequest, DateTime?>? capture = null) =>
        _clientMock.Setup(c => c.SyncVneidVehiclesAsync(It.IsAny<SyncVneidVehiclesRequest>(), It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback<SyncVneidVehiclesRequest, Metadata, DateTime?, CancellationToken>((r, _, d, _) => capture?.Invoke(r, d))
            .Returns(Call(response));

    [Fact]
    public async Task Sync_ShouldSendEveryVehicleForTheUserWithADeadline()
    {
        // Arrange
        SyncVneidVehiclesRequest? sent = null;
        DateTime? deadline = null;
        VehicleServiceAnswers(Task.FromResult(new SyncVneidVehiclesResponse()), (r, d) => (sent, deadline) = (r, d));

        // Act
        await _gateway.SyncVneidVehiclesAsync(_userId, Cars);

        // Assert
        sent!.UserId.Should().Be(_userId.ToString());
        sent.Vehicles.Select(v => v.LicensePlate).Should().Equal("51K-123.45", "30A-888.88");
        sent.Vehicles[0].EngineType.Should().Be("ev");
        deadline.Should().BeCloseTo(DateTime.UtcNow + VehicleSyncGrpcGateway.Deadline, TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Sync_WithNoVehicles_ShouldNotCallVehicleService()
    {
        // Act
        await _gateway.SyncVneidVehiclesAsync(_userId, []);

        // Assert
        _clientMock.Verify(c => c.SyncVneidVehiclesAsync(It.IsAny<SyncVneidVehiclesRequest>(), It.IsAny<Metadata>(),
            It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Sync_WithMissingClaimFields_ShouldSendEmptyStringsInsteadOfThrowing()
    {
        // Arrange: a real token may omit fields, which the JSON reader turns into nulls
        SyncVneidVehiclesRequest? sent = null;
        VehicleServiceAnswers(Task.FromResult(new SyncVneidVehiclesResponse()), (r, _) => sent = r);
        IReadOnlyList<VneidVehicle> partial = [new("51K-123.45", "Car", null!, null!, null!, null!), null!];

        // Act
        var act = () => _gateway.SyncVneidVehiclesAsync(_userId, partial);

        // Assert
        await act.Should().NotThrowAsync();
        sent!.Vehicles.Should().ContainSingle().Which.Brand.Should().BeEmpty();
    }

    [Fact]
    public async Task Sync_WithBadVehicleUrl_ShouldNotThrow()
    {
        // Arrange: the channel is built on first use, so a bad URL surfaces inside the gateway
        var gateway = new VehicleSyncGrpcGateway(
            new Lazy<VehicleGrpc.VehicleGrpcClient>(() => new VehicleGrpc.VehicleGrpcClient(Grpc.Net.Client.GrpcChannel.ForAddress("not a url"))),
            NullLogger<VehicleSyncGrpcGateway>.Instance, TimeProvider.System);

        // Act
        var act = () => gateway.SyncVneidVehiclesAsync(_userId, Cars);

        // Assert
        await act.Should().NotThrowAsync();
    }

    [Theory]
    [InlineData(StatusCode.Unavailable)]
    [InlineData(StatusCode.DeadlineExceeded)]
    [InlineData(StatusCode.Internal)]
    public async Task Sync_WhenVehicleServiceFails_ShouldNotThrow(StatusCode status)
    {
        // Arrange
        VehicleServiceAnswers(Task.FromException<SyncVneidVehiclesResponse>(new RpcException(new Status(status, "down"))));

        // Act
        var act = () => _gateway.SyncVneidVehiclesAsync(_userId, Cars);

        // Assert: the login must go on
        await act.Should().NotThrowAsync();
    }
}
