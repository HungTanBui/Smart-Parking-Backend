using Grpc.Core;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Shared.Grpc.Workforce;

namespace SmartParking.Parking.Infrastructure.Workforce;

/// <summary>
/// gRPC client of the Workforce service.
/// </summary>
public sealed class WorkforceGrpcGateway : IWorkforceGateway
{
    private readonly WorkforceGrpc.WorkforceGrpcClient _client;

    /// <summary>
    /// Creates the gateway.
    /// </summary>
    /// <param name="client">The Workforce gRPC client.</param>
    public WorkforceGrpcGateway(WorkforceGrpc.WorkforceGrpcClient client)
    {
        _client = client;
    }

    /// <summary>
    /// Removes a staff member's unstarted shifts at a lot.
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of shifts removed.</returns>
    public async Task<int> ReleaseStaffFromLotAsync(Guid staffUserId, Guid lotId, CancellationToken cancellationToken)
    {
        var response = await _client.ReleaseStaffFromLotAsync(
            new ReleaseStaffFromLotRequest { StaffUserId = staffUserId.ToString(), ParkingLotId = lotId.ToString() },
            cancellationToken: cancellationToken);
        return response.RemovedShifts;
    }

    /// <summary>
    /// Whether the staff member is on shift at the lot now.
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the staff member may act at the lot now.</returns>
    public async Task<bool> IsStaffOnShiftAsync(Guid staffUserId, Guid lotId, CancellationToken cancellationToken)
    {
        try
        {
            var response = await _client.IsStaffOnShiftAsync(
                new IsStaffOnShiftRequest { StaffUserId = staffUserId.ToString(), ParkingLotId = lotId.ToString() },
                deadline: DateTime.UtcNow.AddSeconds(3),
                cancellationToken: cancellationToken);
            return response.OnShift;
        }
        catch (RpcException) when (!cancellationToken.IsCancellationRequested)
        {
            // Lot assignment was already checked; a Workforce outage must not stop the gate from working.
            return true;
        }
    }
}
