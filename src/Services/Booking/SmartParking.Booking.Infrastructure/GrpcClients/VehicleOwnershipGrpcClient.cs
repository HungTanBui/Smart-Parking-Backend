using SmartParking.Shared.Contracts.Auditing;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Exceptions;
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
            if (!vehicle.IsActive)
            {
                return false;
            }

            if (Guid.TryParse(vehicle.OwnerUserId, out var owner) && owner == userId)
            {
                return true;
            }

            // Shared users may book; Vehicle owns the share rules. Its IsOwner means "owner or active share".
            var response = await client.ValidateVehicleOwnershipAsync(
                new ValidateVehicleOwnershipRequest { VehicleId = vehicle.VehicleId, UserId = userId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);
            return response.IsOwner;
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

    /// <summary>
    /// Queries the Vehicle microservice for the engine type of an active registered vehicle by plate number.
    /// Fails closed by throwing <see cref="ServiceUnavailableException"/> if Vehicle is unreachable.
    /// </summary>
    /// <param name="plateNumber">License plate number.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Lowercase engine type (<c>gas/oil</c>, <c>ev</c>, or <c>hybrid</c>), or <c>null</c> if not found or inactive.</returns>
    public async Task<string?> GetEngineTypeByPlateAsync(string plateNumber, CancellationToken cancellationToken = default)
    {
        try
        {
            var vehicle = await client.GetVehicleByPlateAsync(
                new GetVehicleByPlateRequest { LicensePlate = plateNumber.Trim() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            if (!vehicle.IsActive)
            {
                return null;
            }

            return string.IsNullOrWhiteSpace(vehicle.EngineType)
                ? "gas/oil"
                : vehicle.EngineType.Trim().ToLowerInvariant();
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
        catch (RpcException ex)
        {
            logger.LogError(ex, "Vehicle service unavailable while checking engine type for plate {PlateNumber}", PiiMask.Plate(plateNumber));
            throw new ServiceUnavailableException("Không thể kết nối đến dịch vụ quản lý phương tiện.");
        }
    }
}
