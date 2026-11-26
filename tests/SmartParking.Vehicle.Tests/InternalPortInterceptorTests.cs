using Grpc.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using SmartParking.Vehicle.API.Grpc;

namespace SmartParking.Vehicle.Tests;

public class InternalPortInterceptorTests
{
    /// <summary>Call context carrying an HttpContext the way Grpc.AspNetCore exposes it to GetHttpContext().</summary>
    private sealed class PortCallContext : ServerCallContext
    {
        /// <summary>Creates a call context carrying the local connection port.</summary>
        /// <param name="localPort">The local listening port.</param>
        public PortCallContext(int localPort)
        {
            var http = new DefaultHttpContext();
            http.Connection.LocalPort = localPort;
            UserState["__HttpContext"] = http;
        }

        protected override string MethodCore => "/vehicle.VehicleGrpc/GetVehicleByPlate";
        protected override string HostCore => "localhost:5103";
        protected override string PeerCore => "ipv4:127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => new();
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => new();
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());
        /// <summary>Rejects context propagation, which these tests do not use.</summary>
        /// <param name="options">Propagation options.</param>
        /// <returns>No token is created.</returns>
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotSupportedException();
        /// <summary>Accepts response headers without a transport.</summary>
        /// <param name="responseHeaders">The response headers.</param>
        /// <returns>A completed task.</returns>
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }

    /// <summary>Creates an interceptor with the configured internal address.</summary>
    /// <param name="grpcUrl">The internal URL, or null to use the default.</param>
    /// <returns>The interceptor.</returns>
    private static InternalPortInterceptor Create(string? grpcUrl) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Kestrel:Endpoints:gRpc:Url"] = grpcUrl }).Build());

    /// <summary>Invokes the interceptor with a continuation that returns a sentinel response.</summary>
    /// <param name="interceptor">The interceptor.</param>
    /// <param name="localPort">The local connection port.</param>
    /// <returns>The sentinel response when allowed.</returns>
    private static Task<string> Call(InternalPortInterceptor interceptor, int localPort) =>
        interceptor.UnaryServerHandler("req", new PortCallContext(localPort), (_, _) => Task.FromResult("ok"));

    /// <summary>Checks calls arriving through another port cannot reach the service.</summary>
    /// <param name="grpcUrl">The configured internal address.</param>
    /// <param name="localPort">The actual connection port.</param>
    /// <returns>The access assertion task.</returns>
    [Theory]
    [InlineData("http://+:5103", 5001)]
    [InlineData(null, 5001)]
    public async Task CallOnAnotherPort_IsPermissionDenied(string? grpcUrl, int localPort)
    {
        var act = () => Call(Create(grpcUrl), localPort);

        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.PermissionDenied);
    }

    /// <summary>Checks configured and default internal ports allow the continuation.</summary>
    /// <param name="grpcUrl">The configured internal address.</param>
    /// <param name="localPort">The actual connection port.</param>
    /// <returns>The access assertion task.</returns>
    [Theory]
    [InlineData("http://+:5103", 5103)]
    [InlineData("http://localhost:6103", 6103)]
    [InlineData(null, 5103)]
    public async Task CallOnTheGrpcPort_ReachesTheService(string? grpcUrl, int localPort)
    {
        (await Call(Create(grpcUrl), localPort)).Should().Be("ok");
    }
}
