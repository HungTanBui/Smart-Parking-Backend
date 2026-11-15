using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Identity.Application.Interfaces.Auth;
using SmartParking.Shared.Grpc.Vehicle;

namespace SmartParking.Identity.Infrastructure.GrpcClients;

public class VehicleSyncGrpcGateway : IVehicleSyncGateway
{
    // Runs inside the login request, so a slow Vehicle service must not hold the user for long
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(3);

    // Lazy so a bad GrpcServices:VehicleUrl fails inside the try below instead of breaking every VNeID login
    private readonly Lazy<VehicleGrpc.VehicleGrpcClient> _client;
    private readonly ILogger<VehicleSyncGrpcGateway> _logger;
    private readonly TimeProvider _time;

    /// <summary>
    /// Creates the gateway.
    /// </summary>
    /// <param name="client">gRPC client of the Vehicle service, created on first use.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="time">Clock used for the call deadline.</param>
    public VehicleSyncGrpcGateway(Lazy<VehicleGrpc.VehicleGrpcClient> client, ILogger<VehicleSyncGrpcGateway> logger, TimeProvider time)
    {
        _client = client;
        _logger = logger;
        _time = time;
    }

    /// <inheritdoc />
    public async Task SyncVneidVehiclesAsync(Guid userId, IReadOnlyList<VneidVehicle> vehicles, CancellationToken cancellationToken = default)
    {
        if (vehicles.Count == 0) return;

        try
        {
            // Claim fields can be missing (null) in a real token, and protobuf strings reject null
            var request = new SyncVneidVehiclesRequest { UserId = userId.ToString() };
            request.Vehicles.AddRange(vehicles.Where(v => v != null).Select(v => new VneidVehicleItem
            {
                LicensePlate = v.LicensePlate ?? "",
                VehicleType = v.VehicleType ?? "",
                EngineType = v.EngineType ?? "",
                Brand = v.Brand ?? "",
                Model = v.Model ?? "",
                Color = v.Color ?? ""
            }));

            var response = await _client.Value.SyncVneidVehiclesAsync(
                request, deadline: _time.GetUtcNow().UtcDateTime + Deadline, cancellationToken: cancellationToken);
            _logger.LogInformation("VNeID vehicle sync for user {UserId}: {Results}", userId,
                string.Join(", ", response.Results.Select(r => $"{r.LicensePlate}={r.Outcome}")));
        }
        catch (Exception ex) when (ex is not OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "VNeID vehicle sync failed for user {UserId}; login continues without it.", userId);
        }
    }
}
