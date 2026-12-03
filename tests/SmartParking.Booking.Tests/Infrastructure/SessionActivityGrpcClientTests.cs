using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Infrastructure.GrpcClients;
using SmartParking.Shared.Grpc.Session;

namespace SmartParking.Booking.Tests.Infrastructure;

public class SessionActivityGrpcClientTests
{
    /// <summary>The existing RPC returns occupancy and receives deadline and cancellation.</summary>
    /// <param name="active">RPC occupancy result.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HasActiveSession_ReturnsRpcResult(bool active)
    {
        using var cancellation = new CancellationTokenSource();
        var client = new Mock<SessionGrpc.SessionGrpcClient>();
        client.Setup(x => x.HasActiveSessionByPlateAsync(
                It.Is<HasActiveSessionByPlateRequest>(r => r.PlateNumber == "51A-12345"),
                It.IsAny<Metadata>(), It.Is<DateTime?>(d => d > DateTime.UtcNow), cancellation.Token))
            .Returns(new AsyncUnaryCall<HasActiveSessionByPlateResponse>(
                Task.FromResult(new HasActiveSessionByPlateResponse { HasActiveSession = active }),
                Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { }));
        var gateway = new SessionActivityGrpcClient(client.Object, NullLogger<SessionActivityGrpcClient>.Instance);

        (await gateway.HasActiveSessionAsync(" 51A-12345 ", cancellation.Token)).Should().Be(active);
        client.VerifyAll();
    }

    /// <summary>Unavailable or unsupported Session RPCs must never be treated as a free plate.</summary>
    /// <param name="status">RPC failure code.</param>
    /// <returns>The completed test.</returns>
    [Theory]
    [InlineData(StatusCode.Unavailable)]
    [InlineData(StatusCode.DeadlineExceeded)]
    [InlineData(StatusCode.NotFound)]
    [InlineData(StatusCode.Unimplemented)]
    public async Task HasActiveSession_WhenRpcFails_Throws(StatusCode status)
    {
        var client = new Mock<SessionGrpc.SessionGrpcClient>();
        client.Setup(x => x.HasActiveSessionByPlateAsync(It.IsAny<HasActiveSessionByPlateRequest>(),
                It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(status, "unavailable")));
        var gateway = new SessionActivityGrpcClient(client.Object, NullLogger<SessionActivityGrpcClient>.Instance);

        var act = () => gateway.HasActiveSessionAsync("51A-12345");

        await act.Should().ThrowAsync<ServiceUnavailableException>();
    }
}
