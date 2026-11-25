using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.Vehicle;

namespace SmartParking.Booking.Tests.Infrastructure;

public class VehicleOwnershipGrpcClientTests
{
    /// <summary>An owner can book without a share lookup.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Owner_ReturnsTrueWithoutValidation()
    {
        var userId = Guid.NewGuid();
        var client = CreateClient(new GetVehicleByIdResponse { IsActive = true, OwnerUserId = userId.ToString() });
        var gateway = CreateGateway(client);
        (await gateway.IsPlateOwnedByAsync(userId, "51A-12345")).Should().BeTrue();
        VerifyNoValidation(client);
    }

    /// <summary>Vehicle decides whether a non-owner has an active share.</summary>
    /// <param name="allowed">Vehicle's ownership validation result.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NonOwner_ReturnsValidationResult(bool allowed)
    {
        var userId = Guid.NewGuid();
        using var cancellation = new CancellationTokenSource();
        var client = CreateClient(new GetVehicleByIdResponse { IsActive = true, OwnerUserId = Guid.NewGuid().ToString(), VehicleId = "VEH-123" });
        client.Setup(x => x.ValidateVehicleOwnershipAsync(
                It.Is<ValidateVehicleOwnershipRequest>(r => r.VehicleId == "VEH-123" && r.UserId == userId.ToString()),
                It.IsAny<Metadata>(), It.Is<DateTime?>(d => d > DateTime.UtcNow), cancellation.Token))
            .Returns(Call(new ValidateVehicleOwnershipResponse { IsOwner = allowed }));
        var gateway = CreateGateway(client);
        (await gateway.IsPlateOwnedByAsync(userId, "51A-12345", cancellation.Token)).Should().Be(allowed);
        client.VerifyAll();
    }

    /// <summary>Inactive vehicles cannot be booked, even when shared.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task Inactive_ReturnsFalseWithoutValidation()
    {
        var client = CreateClient(new GetVehicleByIdResponse { IsActive = false });
        (await CreateGateway(client).IsPlateOwnedByAsync(Guid.NewGuid(), "51A-12345")).Should().BeFalse();
        VerifyNoValidation(client);
    }

    /// <summary>Plate lookup failures deny booking.</summary>
    /// <param name="status">RPC failure code.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(StatusCode.NotFound)]
    [InlineData(StatusCode.Unavailable)]
    public async Task PlateLookupFails_ReturnsFalse(StatusCode status)
    {
        var client = new Mock<VehicleGrpc.VehicleGrpcClient>();
        client.Setup(x => x.GetVehicleByPlateAsync(It.IsAny<GetVehicleByPlateRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(status, "failure")));
        (await CreateGateway(client).IsPlateOwnedByAsync(Guid.NewGuid(), "51A-12345")).Should().BeFalse();
        VerifyNoValidation(client);
    }

    /// <summary>Share lookup failures deny booking.</summary>
    /// <returns>The completed test.</returns>
    [Fact]
    public async Task ValidationUnavailable_ReturnsFalse()
    {
        var client = CreateClient(new GetVehicleByIdResponse { IsActive = true, OwnerUserId = Guid.NewGuid().ToString(), VehicleId = "VEH-123" });
        client.Setup(x => x.ValidateVehicleOwnershipAsync(It.IsAny<ValidateVehicleOwnershipRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unavailable, "failure")));
        (await CreateGateway(client).IsPlateOwnedByAsync(Guid.NewGuid(), "51A-12345")).Should().BeFalse();
        client.VerifyAll();
    }

    /// <summary>Creates a mock Vehicle client with a plate response.</summary>
    /// <param name="vehicle">The plate lookup response.</param>
    /// <returns>The mock client.</returns>
    private static Mock<VehicleGrpc.VehicleGrpcClient> CreateClient(GetVehicleByIdResponse vehicle)
    {
        var client = new Mock<VehicleGrpc.VehicleGrpcClient>();
        client.Setup(x => x.GetVehicleByPlateAsync(It.IsAny<GetVehicleByPlateRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(Call(vehicle));
        return client;
    }

    /// <summary>Creates the client under test.</summary>
    /// <param name="client">The mocked RPC client.</param>
    /// <returns>The gateway under test.</returns>
    private static VehicleOwnershipGrpcClient CreateGateway(Mock<VehicleGrpc.VehicleGrpcClient> client) =>
        new(client.Object, NullLogger<VehicleOwnershipGrpcClient>.Instance);

    /// <summary>Wraps a response in a completed RPC call.</summary>
    /// <typeparam name="T">The response type.</typeparam>
    /// <param name="response">The RPC response.</param>
    /// <returns>The completed call.</returns>
    private static AsyncUnaryCall<T> Call<T>(T response) => new(
        Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    /// <summary>Checks that ownership validation was not requested.</summary>
    /// <param name="client">The mocked RPC client.</param>
    private static void VerifyNoValidation(Mock<VehicleGrpc.VehicleGrpcClient> client) =>
        client.Verify(x => x.ValidateVehicleOwnershipAsync(It.IsAny<ValidateVehicleOwnershipRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()), Times.Never);
}
