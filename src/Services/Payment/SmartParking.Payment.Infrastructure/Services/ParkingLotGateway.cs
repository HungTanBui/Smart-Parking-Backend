using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// gRPC client to Parking Service for lot manager and staff assignment checks.
/// </summary>
public class ParkingLotGateway : IParkingLotGateway
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);
    private readonly ParkingLotGrpc.ParkingLotGrpcClient _client;
    private readonly ILogger<ParkingLotGateway> _logger;

    /// <summary>
    /// Initializes the gateway.
    /// </summary>
    /// <param name="client">Parking lot gRPC client.</param>
    /// <param name="logger">Logger.</param>
    public ParkingLotGateway(ParkingLotGrpc.ParkingLotGrpcClient client, ILogger<ParkingLotGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<Guid?> GetLotManagerIdAsync(Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetParkingLotByIdAsync(
                new GetParkingLotByIdRequest { ParkingLotId = parkingLotId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return Guid.TryParse(response.ManagerUserId, out var managerId) ? managerId : null;
        }
        catch (RpcException ex)
        {
            // Fail closed: an unreachable Parking service must not widen who may record cash.
            _logger.LogWarning(ex, "Failed to fetch manager of ParkingLotId {LotId}", parkingLotId);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> IsStaffOnDutyAsync(Guid staffUserId, Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.CheckStaffLotAssignmentAsync(
                new CheckStaffLotAssignmentRequest
                {
                    StaffUserId = staffUserId.ToString(),
                    ParkingLotId = parkingLotId.ToString()
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return response.IsAssigned;
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "Failed to check assignment of staff {StaffId} at ParkingLotId {LotId}", staffUserId, parkingLotId);
            return false;
        }
    }

    /// <inheritdoc/>
    public async Task NotifyLotRevenueChangedAsync(Guid parkingLotId, string reason, CancellationToken cancellationToken = default)
    {
        if (parkingLotId == Guid.Empty)
        {
            return;
        }

        try
        {
            await _client.NotifyLotRevenueChangedAsync(
                new NotifyLotRevenueChangedRequest
                {
                    ParkingLotId = parkingLotId.ToString(),
                    Reason = string.IsNullOrWhiteSpace(reason) ? "revenue" : reason.Trim()
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Best-effort real-time hint: dashboard polling covers transient Parking outages.
            _logger.LogWarning(ex, "Best-effort NotifyLotRevenueChanged failed for ParkingLotId {LotId}", parkingLotId);
        }
    }
}
