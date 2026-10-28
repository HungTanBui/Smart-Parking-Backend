using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Identity.Infrastructure.GrpcClients;

public class StaffAssignmentGrpcGateway : IStaffAssignmentGrpcGateway
{
    private readonly ParkingLotGrpc.ParkingLotGrpcClient? _client;
    private readonly ILogger<StaffAssignmentGrpcGateway> _logger;

    public StaffAssignmentGrpcGateway(
        ILogger<StaffAssignmentGrpcGateway> logger,
        ParkingLotGrpc.ParkingLotGrpcClient? client = null)
    {
        _logger = logger;
        _client = client;
    }

    public async Task<IReadOnlyDictionary<Guid, StaffAssignmentSummary>> GetActiveAssignmentsAsync(
        IEnumerable<Guid>? staffUserIds = null,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<Guid, StaffAssignmentSummary>();
        if (_client == null)
        {
            return result;
        }

        try
        {
            var request = new GetActiveStaffAssignmentsRequest();
            if (staffUserIds != null)
            {
                foreach (var id in staffUserIds)
                {
                    request.StaffUserIds.Add(id.ToString());
                }
            }

            var response = await _client.GetActiveStaffAssignmentsAsync(
                request,
                cancellationToken: cancellationToken);

            foreach (var item in response.Assignments)
            {
                if (Guid.TryParse(item.StaffUserId, out var staffId) &&
                    Guid.TryParse(item.AssignmentId, out var assignId) &&
                    Guid.TryParse(item.ParkingLotId, out var lotId))
                {
                    result[staffId] = new StaffAssignmentSummary(
                        assignId,
                        staffId,
                        lotId,
                        item.LotName,
                        item.LotCode,
                        DateTimeOffset.TryParse(item.AssignedFrom, out var dto) ? dto : DateTimeOffset.UtcNow
                    );
                }
            }
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "gRPC call to ParkingLotGrpcService failed when fetching active staff assignments: {Status}", ex.Status);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unexpected error fetching active staff assignments from ParkingService.");
        }

        return result;
    }
}
