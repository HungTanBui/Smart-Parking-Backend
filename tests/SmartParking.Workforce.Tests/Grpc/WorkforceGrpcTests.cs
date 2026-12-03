using Grpc.Core;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using SmartParking.Shared.Grpc.Workforce;
using SmartParking.Workforce.API.Grpc;
using SmartParking.Workforce.Application.Features.Shifts;

namespace SmartParking.Workforce.Tests.Grpc;

/// <summary>A gRPC call context for unit tests; the local port is what <see cref="InternalPortInterceptor"/> checks.</summary>
internal sealed class TestCallContext : ServerCallContext
{
    /// <summary>
    /// Creates the context.
    /// </summary>
    /// <param name="localPort">The port the call arrived on.</param>
    public TestCallContext(int localPort = InternalPortInterceptor.DefaultGrpcPort)
    {
        var http = new DefaultHttpContext();
        http.Connection.LocalPort = localPort;
        UserState["__HttpContext"] = http;
    }

    protected override string MethodCore => "/workforce.WorkforceGrpc/ReleaseStaffFromLot";
    protected override string HostCore => "localhost:5110";
    protected override string PeerCore => "ipv4:127.0.0.1";
    protected override DateTime DeadlineCore => DateTime.MaxValue;
    protected override Metadata RequestHeadersCore => new();
    protected override CancellationToken CancellationTokenCore => CancellationToken.None;
    protected override Metadata ResponseTrailersCore => new();
    protected override Status StatusCore { get; set; }
    protected override WriteOptions? WriteOptionsCore { get; set; }
    protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());
    protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotSupportedException();
    protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
}

/// <summary>The internal gRPC endpoint Parking calls, and the guard that keeps it off the public port.</summary>
public class WorkforceGrpcTests
{
    [Fact]
    public async Task ReleaseStaffFromLot_SendsTheCommand_AndReturnsHowManyShiftsWereRemoved()
    {
        var staffId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var sender = new Mock<ISender>();
        sender.Setup(x => x.Send(new ReleaseStaffFromLotCommand(staffId, lotId), It.IsAny<CancellationToken>())).ReturnsAsync(3);

        var response = await new WorkforceGrpcService(sender.Object).ReleaseStaffFromLot(
            new ReleaseStaffFromLotRequest { StaffUserId = staffId.ToString(), ParkingLotId = lotId.ToString() },
            new TestCallContext());

        response.RemovedShifts.Should().Be(3);
    }

    [Theory]
    [InlineData("not-a-guid", "00000000-0000-0000-0000-000000000001")]
    [InlineData("00000000-0000-0000-0000-000000000001", "")]
    public async Task ReleaseStaffFromLot_WithBadIds_IsInvalidArgument_AndSendsNothing(string staffId, string lotId)
    {
        var sender = new Mock<ISender>();

        var act = () => new WorkforceGrpcService(sender.Object).ReleaseStaffFromLot(
            new ReleaseStaffFromLotRequest { StaffUserId = staffId, ParkingLotId = lotId },
            new TestCallContext());

        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
        sender.Verify(x => x.Send(It.IsAny<ReleaseStaffFromLotCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static InternalPortInterceptor Interceptor(string? grpcUrl) =>
        new(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Kestrel:Endpoints:gRpc:Url"] = grpcUrl })
            .Build());

    private static Task<string> CallAsync(InternalPortInterceptor interceptor, int localPort) =>
        interceptor.UnaryServerHandler("req", new TestCallContext(localPort), (_, _) => Task.FromResult("ok"));

    [Theory]
    [InlineData("http://+:5110", 5010)]
    [InlineData(null, 5010)]
    public async Task CallOnAnotherPort_IsPermissionDenied(string? grpcUrl, int localPort)
    {
        var act = () => CallAsync(Interceptor(grpcUrl), localPort);

        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.PermissionDenied);
    }

    [Theory]
    [InlineData("http://+:5110", 5110)]
    [InlineData("http://localhost:6110", 6110)]
    [InlineData(null, 5110)]
    public async Task CallOnTheGrpcPort_ReachesTheService(string? grpcUrl, int localPort)
    {
        (await CallAsync(Interceptor(grpcUrl), localPort)).Should().Be("ok");
    }
}
