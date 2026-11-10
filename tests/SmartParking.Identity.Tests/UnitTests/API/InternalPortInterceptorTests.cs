using FluentAssertions;
using Grpc.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using SmartParking.Identity.API.Grpc;
using Xunit;

namespace SmartParking.Identity.Tests.UnitTests.API;

public class InternalPortInterceptorTests
{
    /// <summary>Call context carrying an HttpContext the way Grpc.AspNetCore exposes it to GetHttpContext().</summary>
    private sealed class PortCallContext : ServerCallContext
    {
        public PortCallContext(int localPort)
        {
            var http = new DefaultHttpContext();
            http.Connection.LocalPort = localPort;
            UserState["__HttpContext"] = http;
        }

        protected override string MethodCore => "/identity.IdentityGrpc/GetUserById";
        protected override string HostCore => "localhost:5101";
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

    private static InternalPortInterceptor Create(string? grpcUrl) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Kestrel:Endpoints:gRpc:Url"] = grpcUrl }).Build());

    private static Task<string> Call(InternalPortInterceptor interceptor, int localPort) =>
        interceptor.UnaryServerHandler("req", new PortCallContext(localPort), (_, _) => Task.FromResult("ok"));

    [Theory]
    [InlineData("http://+:5101", 5001)]
    [InlineData(null, 5001)]
    public async Task CallOnAnotherPort_IsPermissionDenied(string? grpcUrl, int localPort)
    {
        var act = () => Call(Create(grpcUrl), localPort);

        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.PermissionDenied);
    }

    [Theory]
    [InlineData("http://+:5101", 5101)]
    [InlineData("http://localhost:6101", 6101)]
    [InlineData(null, 5101)]
    public async Task CallOnTheGrpcPort_ReachesTheService(string? grpcUrl, int localPort)
    {
        (await Call(Create(grpcUrl), localPort)).Should().Be("ok");
    }
}
