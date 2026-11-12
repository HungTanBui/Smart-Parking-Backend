using Grpc.Core;
using Grpc.Core.Interceptors;

namespace SmartParking.Notification.API.Grpc;

/// <summary>
/// Rejects gRPC calls that did not arrive on the internal gRPC port (Kestrel:Endpoints:gRpc:Url).
/// </summary>
public class InternalPortInterceptor : Interceptor
{
    /// <summary>Port of the gRPC endpoint when Kestrel:Endpoints:gRpc:Url is not set.</summary>
    public const int DefaultGrpcPort = 5109;

    private readonly int _grpcPort;

    /// <summary>
    /// Creates the interceptor.
    /// </summary>
    /// <param name="configuration">Configuration (Kestrel:Endpoints:gRpc:Url).</param>
    public InternalPortInterceptor(IConfiguration configuration)
    {
        var url = configuration["Kestrel:Endpoints:gRpc:Url"];
        _grpcPort = string.IsNullOrWhiteSpace(url) ? DefaultGrpcPort : BindingAddress.Parse(url).Port;
    }

    // shortcut: only unary calls are guarded (notification.proto has no streaming RPC), override the streaming handlers when one is added.
    /// <inheritdoc />
    public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        if (context.GetHttpContext().Connection.LocalPort != _grpcPort)
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Internal endpoint."));
        }

        return continuation(request, context);
    }
}

