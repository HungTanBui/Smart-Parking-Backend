using Grpc.Core;
using Grpc.Core.Interceptors;
using SmartParking.Shared.Grpc.Security;

namespace SmartParking.Parking.API.Grpc;

/// <summary>
/// Rejects gRPC calls that did not arrive on the internal gRPC port (Kestrel:Endpoints:gRpc:Url)
/// and authorizes caller service identity for state-mutating Parking RPCs.
/// </summary>
public class InternalPortInterceptor : Interceptor
{
    /// <summary>Port of the gRPC endpoint when Kestrel:Endpoints:gRpc:Url is not set.</summary>
    public const int DefaultGrpcPort = 5102;

    private static readonly Dictionary<string, string[]> AllowedMutatingCallers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HoldSlot"] = ["Booking"],
        ["ReleaseSlotHold"] = ["Booking", "Session"],
        ["ReserveSlot"] = ["Booking", "Session"],
        ["ConfirmReservation"] = ["Payment", "Booking"],
        ["OccupySlot"] = ["Session"],
        ["ReleaseSlot"] = ["Session", "Booking"]
    };

    private readonly int _grpcPort;
    private readonly IConfiguration _configuration;

    /// <summary>
    /// Creates the interceptor.
    /// </summary>
    /// <param name="configuration">Configuration (Kestrel:Endpoints:gRpc:Url and InternalGrpc auth settings).</param>
    public InternalPortInterceptor(IConfiguration configuration)
    {
        _configuration = configuration;
        var url = configuration["Kestrel:Endpoints:gRpc:Url"];
        _grpcPort = string.IsNullOrWhiteSpace(url) ? DefaultGrpcPort : BindingAddress.Parse(url).Port;
    }

    // shortcut: only unary calls are guarded (parking_lot.proto has no streaming RPC), override the streaming handlers when one is added.
    /// <summary>
    /// Enforces the internal gRPC port and caller allowlist on unary Parking RPCs.
    /// </summary>
    /// <typeparam name="TRequest">gRPC request type.</typeparam>
    /// <typeparam name="TResponse">gRPC response type.</typeparam>
    /// <param name="request">Incoming request message.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <param name="continuation">Next unary handler in the pipeline.</param>
    /// <returns>The unary RPC response.</returns>
    public override Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        if (context.GetHttpContext().Connection.LocalPort != _grpcPort)
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Internal endpoint."));
        }

        InternalGrpcAuthHelper.AuthorizeMutatingCall(context, _configuration, AllowedMutatingCallers);

        return continuation(request, context);
    }
}

