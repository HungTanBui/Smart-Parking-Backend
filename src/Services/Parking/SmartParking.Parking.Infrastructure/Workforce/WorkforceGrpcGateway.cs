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
}
