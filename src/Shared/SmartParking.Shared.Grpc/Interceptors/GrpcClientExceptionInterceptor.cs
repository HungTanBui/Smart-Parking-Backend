using Grpc.Core;
using Grpc.Core.Interceptors;
using Microsoft.Extensions.Logging;

namespace SmartParking.Shared.Grpc.Interceptors
{
    /// <summary>
    /// Grpc Client Exception Interceptor following Project.CleanArchitecture template.
    /// </summary>
    public class GrpcClientExceptionInterceptor : Interceptor
    {
        private readonly ILogger<GrpcClientExceptionInterceptor> logger;

        public GrpcClientExceptionInterceptor(ILogger<GrpcClientExceptionInterceptor> logger)
        {
            this.logger = logger;
        }

        public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
            TRequest request,
            ClientInterceptorContext<TRequest, TResponse> context,
            AsyncUnaryCallContinuation<TRequest, TResponse> continuation)
        {
            if (this.logger.IsEnabled(LogLevel.Information))
            {
                this.logger.LogInformation("Start call Grpc: {Method}", context.Method.FullName);
            }

            var call = continuation(request, context);

            return new AsyncUnaryCall<TResponse>(
                    HandleResponseAsync(call.ResponseAsync, context.Method.FullName),
                    call.ResponseHeadersAsync,
                    call.GetStatus,
                    call.GetTrailers,
                    call.Dispose);
        }

        private async Task<TResponse> HandleResponseAsync<TResponse>(Task<TResponse> responseTask, string methodName)
        {
            try
            {
                var response = await responseTask;
                if (this.logger.IsEnabled(LogLevel.Information))
                {
                    this.logger.LogInformation("Call {Method} successfully.", methodName);
                }
                return response;
            }
            catch (RpcException ex)
            {
                if (this.logger.IsEnabled(LogLevel.Error))
                {
                    this.logger.LogError(ex, "Error Grpc when calling {Method}. Status: {StatusCode}, Detail: {Detail}",
                        methodName, ex.StatusCode, ex.Status.Detail);
                }
                throw;
            }
        }
    }
}
