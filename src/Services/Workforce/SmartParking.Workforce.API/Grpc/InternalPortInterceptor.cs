using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Configuration;

namespace SmartParking.Workforce.API.Grpc;

/// <summary>
/// Rejects gRPC calls that did not arrive on the internal gRPC port (Kestrel:Endpoints:gRpc:Url).
/// Prevents bypassing public gateway or access controls via public REST port.
/// </summary>
public class InternalPortInterceptor : Interceptor
{
    /// <summary>
    /// Default internal gRPC port of the Workforce service (5110).
    /// </summary>
    public const int DefaultGrpcPort = 5110;

    private readonly int _grpcPort;

    /// <summary>
    /// Initializes a new instance of <see cref="InternalPortInterceptor"/>.
    /// </summary>
    /// <param name="configuration">Configuration for reading Kestrel:Endpoints:gRpc:Url.</param>
    public InternalPortInterceptor(IConfiguration configuration)
    {
        var url = configuration["Kestrel:Endpoints:gRpc:Url"];
        _grpcPort = string.IsNullOrWhiteSpace(url) ? DefaultGrpcPort : BindingAddress.Parse(url).Port;
    }

    /// <inheritdoc/>
    public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request,
        ServerCallContext context,
        UnaryServerMethod<TRequest, TResponse> continuation)
    {
        var localPort = context.GetHttpContext().Connection.LocalPort;
        if (localPort != _grpcPort)
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Internal endpoint."));
        }

        return continuation(request, context);
    }
}
