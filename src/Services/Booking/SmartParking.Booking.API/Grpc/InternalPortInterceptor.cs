using Grpc.Core;
using Grpc.Core.Interceptors;
using SmartParking.Shared.Grpc.Security;

namespace SmartParking.Booking.API.Grpc;

/// <summary>
/// Rejects gRPC calls that did not arrive on the internal gRPC port (Kestrel:Endpoints:gRpc:Url)
/// and authorizes caller service identity for state-mutating Booking RPCs.
/// </summary>
public class InternalPortInterceptor : Interceptor
{
    /// <summary>
    /// Default internal gRPC port for Booking service (5108).
    /// </summary>
    public const int DefaultGrpcPort = 5108;

    private static readonly Dictionary<string, string[]> AllowedMutatingCallers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ConfirmBooking"] = ["Payment"],
        ["CompleteReservation"] = ["Session"]
    };

    private readonly int _grpcPort;
    private readonly IConfiguration _configuration;

    /// <summary>
    /// Initializes a new instance of <see cref="InternalPortInterceptor"/>.
    /// </summary>
    /// <param name="configuration">Configuration for reading Kestrel:Endpoints:gRpc:Url and InternalGrpc auth settings.</param>
    public InternalPortInterceptor(IConfiguration configuration)
    {
        _configuration = configuration;
        var url = configuration["Kestrel:Endpoints:gRpc:Url"];
        _grpcPort = string.IsNullOrWhiteSpace(url) ? DefaultGrpcPort : BindingAddress.Parse(url).Port;
    }

    /// <summary>
    /// Enforces the internal gRPC port and caller allowlist on unary Booking RPCs.
    /// </summary>
    /// <typeparam name="TRequest">gRPC request type.</typeparam>
    /// <typeparam name="TResponse">gRPC response type.</typeparam>
    /// <param name="request">Incoming request message.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <param name="continuation">Next unary handler in the pipeline.</param>
    /// <returns>The unary RPC response.</returns>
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

        InternalGrpcAuthHelper.AuthorizeMutatingCall(context, _configuration, AllowedMutatingCallers);

        return continuation(request, context);
    }
}
