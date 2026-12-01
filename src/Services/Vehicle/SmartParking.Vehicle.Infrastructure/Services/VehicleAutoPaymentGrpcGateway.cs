using Grpc.Core;
using SmartParking.Shared.Grpc.Payment;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Infrastructure.Services;

/// <summary>Verifies Auto-pay authorization with Payment Service.</summary>
public sealed class VehicleAutoPaymentGrpcGateway(PaymentGrpc.PaymentGrpcClient client) : IVehicleAutoPaymentAuthorization
{
    /// <inheritdoc/>
    public async Task<string> AuthorizeAsync(Guid userId, string pin, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.AuthorizeVehicleAutoPaymentAsync(
                new AuthorizeVehicleAutoPaymentRequest { UserId = userId.ToString(), Pin = pin },
                deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellationToken);
            return response.Error;
        }
        catch (RpcException) when (!cancellationToken.IsCancellationRequested)
        {
            return "Chưa thể xác thực ví SPACEIN. Vui lòng thử lại.";
        }
    }
}
