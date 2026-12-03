using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Identity.Application.Common.Constants;
using SmartParking.Identity.Application.Common.Exceptions;
using SmartParking.Identity.Application.Common.Interfaces;
using SmartParking.Shared.Grpc.ParkingLot;

namespace SmartParking.Identity.Infrastructure.GrpcClients;

public class StaffAssignmentGrpcGateway : IStaffAssignmentGrpcGateway
{
    private readonly ParkingLotGrpc.ParkingLotGrpcClient? _client;
    private readonly ILogger<StaffAssignmentGrpcGateway> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="StaffAssignmentGrpcGateway"/> class.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="client">The optional gRPC client for ParkingLot service.</param>
    public StaffAssignmentGrpcGateway(
        ILogger<StaffAssignmentGrpcGateway> logger,
        ParkingLotGrpc.ParkingLotGrpcClient? client = null)
    {
        _logger = logger;
        _client = client;
    }

    /// <summary>
    /// Retrieves active staff assignments for the specified staff user IDs via gRPC.
    /// </summary>
    /// <param name="staffUserIds">The collection of staff user IDs to query, or null to query all.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A dictionary mapping staff user ID to active assignment summary.</returns>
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
                        DateTimeOffset.TryParse(item.AssignedFrom, out var dto) ? dto.ToUniversalTime() : DateTimeOffset.UtcNow,
                        Guid.TryParse(item.LotManagerUserId, out var managerId) ? managerId : null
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

    /// <summary>
    /// Retrieves every active assignment of one staff member via gRPC, failing closed when Parking cannot answer.
    /// </summary>
    /// <param name="staffUserId">The staff user to look up.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>All active assignments of the staff member, including the manager of each lot.</returns>
    /// <exception cref="ServiceUnavailableException">The gRPC client is missing or the call failed.</exception>
    public async Task<IReadOnlyList<StaffAssignmentSummary>> GetActiveAssignmentsForStaffAsync(
        Guid staffUserId,
        CancellationToken cancellationToken = default)
    {
        if (_client == null)
        {
            _logger.LogError("ParkingLot gRPC client is not configured; cannot check staff assignments.");
            throw new ServiceUnavailableException(ErrorCodes.ServiceUnavailable, UserMessages.StaffAssignmentLookupFailed);
        }

        GetActiveStaffAssignmentsResponse response;
        try
        {
            var request = new GetActiveStaffAssignmentsRequest();
            request.StaffUserIds.Add(staffUserId.ToString());
            response = await _client.GetActiveStaffAssignmentsAsync(request, cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // An empty answer here would read as "no lot", so the caller must see the failure instead.
            _logger.LogError(ex, "gRPC call to ParkingLotGrpcService failed when checking assignments of staff {StaffUserId}.", staffUserId);
            throw new ServiceUnavailableException(ErrorCodes.ServiceUnavailable, UserMessages.StaffAssignmentLookupFailed, null, ex);
        }

        var assignments = new List<StaffAssignmentSummary>();
        foreach (var item in response.Assignments)
        {
            if (Guid.TryParse(item.StaffUserId, out var staffId) && staffId == staffUserId &&
                Guid.TryParse(item.AssignmentId, out var assignId) &&
                Guid.TryParse(item.ParkingLotId, out var lotId))
            {
                assignments.Add(new StaffAssignmentSummary(
                    assignId,
                    staffId,
                    lotId,
                    item.LotName,
                    item.LotCode,
                    DateTimeOffset.TryParse(item.AssignedFrom, out var dto) ? dto.ToUniversalTime() : DateTimeOffset.UtcNow,
                    Guid.TryParse(item.LotManagerUserId, out var managerId) ? managerId : null));
            }
        }

        return assignments;
    }
}
