using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Shared.Grpc.Vehicle;

namespace SmartParking.Booking.Infrastructure.GrpcClients;

/// <inheritdoc />
public sealed class VehicleOwnershipGrpcClient(
    VehicleGrpc.VehicleGrpcClient client,
    ILogger<VehicleOwnershipGrpcClient> logger) : IVehicleOwnershipClient
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

    /// <inheritdoc />
    public async Task<bool> IsPlateOwnedByAsync(Guid userId, string plateNumber, CancellationToken cancellationToken = default)
    {
        try
        {
            var vehicle = await client.GetVehicleByPlateAsync(
                new GetVehicleByPlateRequest { LicensePlate = plateNumber.Trim() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);
            return vehicle.IsActive && Guid.TryParse(vehicle.OwnerUserId, out var owner) && owner == userId;
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return false;
        }
        catch (RpcException ex)
        {
            logger.LogWarning(ex, "Vehicle service unavailable while checking plate ownership for user {UserId}", userId);
            return false;
        }
    }
}
