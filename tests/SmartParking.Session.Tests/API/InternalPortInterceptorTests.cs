using FluentAssertions;
using Grpc.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using SmartParking.Session.API.Grpc;
using Xunit;

namespace SmartParking.Session.Tests.API;

public class InternalPortInterceptorTests
{
    private sealed class PortCallContext : ServerCallContext
    {
        public PortCallContext(int localPort)
        {
            var http = new DefaultHttpContext();
            http.Connection.LocalPort = localPort;
            UserState["__HttpContext"] = http;
        }

        protected override string MethodCore => "/session.SessionGrpc/GetSessionById";
        protected override string HostCore => "localhost:5104";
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
    [InlineData("http://+:5104", 5004)]
    [InlineData(null, 5004)]
    public async Task CallOnAnotherPort_IsPermissionDenied(string? grpcUrl, int localPort)
    {
        var act = () => Call(Create(grpcUrl), localPort);

        (await act.Should().ThrowAsync<RpcException>()).Which.StatusCode.Should().Be(StatusCode.PermissionDenied);
    }

    [Theory]
    [InlineData("http://+:5104", 5104)]
    [InlineData("http://localhost:6104", 6104)]
    [InlineData(null, 5104)]
    public async Task CallOnTheGrpcPort_ReachesTheService(string? grpcUrl, int localPort)
    {
        (await Call(Create(grpcUrl), localPort)).Should().Be("ok");
    }
}
