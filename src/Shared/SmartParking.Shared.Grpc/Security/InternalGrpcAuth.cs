using System.Security.Cryptography;
using System.Text;
using Grpc.Core;
using Grpc.Core.Interceptors;
using Grpc.Net.Client;
using Microsoft.Extensions.Configuration;

namespace SmartParking.Shared.Grpc.Security;

/// <summary>
/// Shared constants and helpers for authenticating internal service-to-service gRPC calls.
/// </summary>
public static class InternalGrpcAuthHelper
{
    /// <summary>Header carrying the calling microservice name (e.g., Payment, Booking, Session).</summary>
    public const string ServiceNameHeader = "x-internal-service-name";

    /// <summary>Header carrying the shared internal gRPC authentication key.</summary>
    public const string ServiceKeyHeader = "x-internal-service-key";

    /// <summary>Configuration key storing the shared internal gRPC secret.</summary>
    public const string SharedSecretConfigKey = "InternalGrpc:SharedSecret";

    /// <summary>Environment variable fallback storing the shared internal gRPC secret.</summary>
    public const string SharedSecretEnvVar = "INTERNAL_GRPC_SHARED_SECRET";

    /// <summary>Configuration key controlling whether internal gRPC auth is mandatory.</summary>
    public const string RequireAuthConfigKey = "InternalGrpc:RequireAuth";

    /// <summary>
    /// Resolves the shared secret used to authenticate internal gRPC requests from configuration or environment.
    /// </summary>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>The trimmed shared secret, or an empty string if unconfigured.</returns>
    public static string ResolveSharedSecret(IConfiguration configuration)
    {
        var configured = configuration[SharedSecretConfigKey];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.Trim();
        }

        var env = Environment.GetEnvironmentVariable(SharedSecretEnvVar);
        return string.IsNullOrWhiteSpace(env) ? string.Empty : env.Trim();
    }

    /// <summary>
    /// Determines whether internal gRPC caller verification is active for the current host configuration.
    /// </summary>
    /// <param name="configuration">Application configuration.</param>
    /// <returns><c>true</c> when internal caller verification must be enforced; otherwise <c>false</c>.</returns>
    public static bool IsAuthEnforced(IConfiguration configuration)
    {
        if (bool.TryParse(configuration[RequireAuthConfigKey], out var required))
        {
            return required;
        }

        return !string.IsNullOrWhiteSpace(ResolveSharedSecret(configuration));
    }

    /// <summary>
    /// Validates caller identity and shared secret when the invoked gRPC method matches a protected mutating RPC.
    /// Throws <see cref="RpcException"/> with <see cref="StatusCode.PermissionDenied"/> on unauthorized callers.
    /// </summary>
    /// <param name="context">Current incoming gRPC call context.</param>
    /// <param name="configuration">Host configuration containing shared secret and enforcement flags.</param>
    /// <param name="allowedCallersByMethodSuffix">Mapping from RPC method name suffix to allowed calling service names.</param>
    public static void AuthorizeMutatingCall(
        ServerCallContext context,
        IConfiguration configuration,
        IReadOnlyDictionary<string, string[]> allowedCallersByMethodSuffix)
    {
        string[]? allowedCallers = null;
        foreach (var entry in allowedCallersByMethodSuffix)
        {
            if (context.Method.EndsWith("/" + entry.Key, StringComparison.OrdinalIgnoreCase))
            {
                allowedCallers = entry.Value;
                break;
            }
        }

        if (allowedCallers == null || !IsAuthEnforced(configuration))
        {
            return;
        }

        var expectedSecret = ResolveSharedSecret(configuration);
        if (string.IsNullOrWhiteSpace(expectedSecret))
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Internal gRPC authentication secret is not configured."));
        }

        var providedKey = context.RequestHeaders.GetValue(ServiceKeyHeader) ?? string.Empty;
        var callerName = context.RequestHeaders.GetValue(ServiceNameHeader);

        if (!ConstantTimeEquals(providedKey, expectedSecret) ||
            string.IsNullOrWhiteSpace(callerName) ||
            !allowedCallers.Any(allowed => string.Equals(allowed, callerName.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Unauthorized internal service caller."));
        }
    }

    /// <summary>
    /// Compares two UTF-8 strings in constant time to avoid timing leaks on shared keys.
    /// </summary>
    /// <param name="left">Provided key.</param>
    /// <param name="right">Expected key.</param>
    /// <returns><c>true</c> if identical; otherwise <c>false</c>.</returns>
    private static bool ConstantTimeEquals(string left, string right)
    {
        var leftBytes = Encoding.UTF8.GetBytes(left);
        var rightBytes = Encoding.UTF8.GetBytes(right);
        if (leftBytes.Length != rightBytes.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }
}

/// <summary>
/// Outgoing gRPC client interceptor that injects caller service name and shared authentication headers.
/// </summary>
public sealed class InternalGrpcClientInterceptor : Interceptor
{
    private readonly string _callerServiceName;
    private readonly string? _sharedSecret;

    /// <summary>
    /// Initializes a new instance of <see cref="InternalGrpcClientInterceptor"/>.
    /// </summary>
    /// <param name="callerServiceName">Logical name of the calling microservice (e.g., Payment, Booking, Session).</param>
    /// <param name="sharedSecret">Shared secret configured for internal gRPC calls, if any.</param>
    public InternalGrpcClientInterceptor(string callerServiceName, string? sharedSecret)
    {
        if (string.IsNullOrWhiteSpace(callerServiceName))
        {
            throw new ArgumentException("Caller service name cannot be empty.", nameof(callerServiceName));
        }

        _callerServiceName = callerServiceName.Trim();
        _sharedSecret = string.IsNullOrWhiteSpace(sharedSecret) ? null : sharedSecret.Trim();
    }

    /// <summary>
    /// Attaches internal caller identity headers before dispatching an asynchronous unary gRPC call.
    /// </summary>
    /// <typeparam name="TRequest">gRPC request message type.</typeparam>
    /// <typeparam name="TResponse">gRPC response message type.</typeparam>
    /// <param name="request">Request payload.</param>
    /// <param name="context">Client interceptor context.</param>
    /// <param name="continuation">Continuation delegate.</param>
    /// <returns>The asynchronous unary call handle.</returns>
    public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        return continuation(request, WithAuthHeaders(context));
    }

    /// <summary>
    /// Attaches internal caller identity headers before dispatching a synchronous unary gRPC call.
    /// </summary>
    /// <typeparam name="TRequest">gRPC request message type.</typeparam>
    /// <typeparam name="TResponse">gRPC response message type.</typeparam>
    /// <param name="request">Request payload.</param>
    /// <param name="context">Client interceptor context.</param>
    /// <param name="continuation">Continuation delegate.</param>
    /// <returns>The synchronous response payload.</returns>
    public override TResponse BlockingUnaryCall<TRequest, TResponse>(
        TRequest request,
        ClientInterceptorContext<TRequest, TResponse> context,
        BlockingUnaryCallContinuation<TRequest, TResponse> continuation)
    {
        return continuation(request, WithAuthHeaders(context));
    }

    /// <summary>
    /// Produces a cloned <see cref="ClientInterceptorContext{TRequest, TResponse}"/> with cloned headers including
    /// caller service identity and shared authentication secret.
    /// </summary>
    /// <typeparam name="TRequest">Request type.</typeparam>
    /// <typeparam name="TResponse">Response type.</typeparam>
    /// <param name="context">Original interceptor context.</param>
    /// <returns>Updated interceptor context carrying auth headers.</returns>
    private ClientInterceptorContext<TRequest, TResponse> WithAuthHeaders<TRequest, TResponse>(
        ClientInterceptorContext<TRequest, TResponse> context)
        where TRequest : class
        where TResponse : class
    {
        var headers = new Metadata();
        if (context.Options.Headers != null)
        {
            foreach (var entry in context.Options.Headers)
            {
                if (!entry.Key.Equals(InternalGrpcAuthHelper.ServiceNameHeader, StringComparison.OrdinalIgnoreCase) &&
                    !entry.Key.Equals(InternalGrpcAuthHelper.ServiceKeyHeader, StringComparison.OrdinalIgnoreCase))
                {
                    headers.Add(entry);
                }
            }
        }

        headers.Add(InternalGrpcAuthHelper.ServiceNameHeader, _callerServiceName);
        if (!string.IsNullOrWhiteSpace(_sharedSecret))
        {
            headers.Add(InternalGrpcAuthHelper.ServiceKeyHeader, _sharedSecret);
        }

        if (DemoShiftBypassContext.IsActive &&
            headers.Get(DemoShiftBypassContext.GrpcMetadataKey) == null)
        {
            headers.Add(DemoShiftBypassContext.GrpcMetadataKey, "true");
        }

        var options = context.Options.WithHeaders(headers);
        return new ClientInterceptorContext<TRequest, TResponse>(context.Method, context.Host, options);
    }
}

/// <summary>
/// Builds intercepted gRPC <see cref="CallInvoker"/> and pooled <see cref="GrpcChannel"/> instances
/// configured with HTTP/2 multiplexing and keep-alive pings for internal service calls.
/// </summary>
public static class InternalGrpcChannelFactory
{
    /// <summary>
    /// Creates a <see cref="GrpcChannel"/> configured with multiple HTTP/2 connections and keep-alive pings
    /// so internal microservice calls stay warm across container bridges.
    /// </summary>
    /// <param name="address">Target internal gRPC endpoint URL.</param>
    /// <returns>Configured <see cref="GrpcChannel"/> instance.</returns>
    public static GrpcChannel CreateChannel(string address)
    {
        var handler = new SocketsHttpHandler
        {
            EnableMultipleHttp2Connections = true,
            PooledConnectionIdleTimeout = Timeout.InfiniteTimeSpan,
            KeepAlivePingDelay = TimeSpan.FromSeconds(60),
            KeepAlivePingTimeout = TimeSpan.FromSeconds(30)
        };

        return GrpcChannel.ForAddress(address, new GrpcChannelOptions
        {
            HttpHandler = handler
        });
    }

    /// <summary>
    /// Creates an intercepted gRPC <see cref="CallInvoker"/> targeting <paramref name="address"/> with caller headers attached.
    /// </summary>
    /// <param name="address">Target internal gRPC endpoint URL.</param>
    /// <param name="configuration">Host configuration containing the internal gRPC shared secret.</param>
    /// <param name="callerServiceName">Logical name of the calling microservice.</param>
    /// <returns>An intercepted <see cref="CallInvoker"/> ready to construct typed gRPC clients.</returns>
    public static CallInvoker CreateCallInvoker(string address, IConfiguration configuration, string callerServiceName)
    {
        var channel = CreateChannel(address);
        var secret = InternalGrpcAuthHelper.ResolveSharedSecret(configuration);
        return channel.Intercept(new InternalGrpcClientInterceptor(callerServiceName, secret));
    }
}
