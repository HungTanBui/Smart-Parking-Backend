using System.Globalization;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Shared.Grpc.ParkingLot;
using SmartParking.Workforce.Application.Common.Exceptions;
using SmartParking.Workforce.Application.Features.Shifts;
using SmartParking.Workforce.Application.Interfaces;

namespace SmartParking.Workforce.Infrastructure.GrpcClients;

/// <summary>
/// Reads lots and lot staff assignments from the Parking service over gRPC.
/// </summary>
public sealed class ParkingLotGrpcGateway : IParkingLotGateway
{
    private readonly ParkingLotGrpc.ParkingLotGrpcClient _client;
    private readonly ILogger<ParkingLotGrpcGateway> _logger;

    /// <summary>
    /// Creates the gateway.
    /// </summary>
    /// <param name="client">The Parking gRPC client.</param>
    /// <param name="logger">Logger.</param>
    public ParkingLotGrpcGateway(ParkingLotGrpc.ParkingLotGrpcClient client, ILogger<ParkingLotGrpcGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <summary>
    /// Gets a lot by id.
    /// </summary>
    /// <param name="lotId">The lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The lot, or null when Parking does not know it.</returns>
    public async Task<LotInfo?> GetSummaryAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var r = await _client.GetParkingLotByIdAsync(
                new GetParkingLotByIdRequest { ParkingLotId = lotId.ToString() }, cancellationToken: cancellationToken);
            return new LotInfo(
                Guid.Parse(r.ParkingLotId),
                r.Code,
                r.Name,
                r.IsActive,
                Guid.TryParse(r.ManagerUserId, out var manager) ? manager : null,
                (decimal)r.Latitude,
                (decimal)r.Longitude,
                r.HasEntrance ? (decimal)r.EntranceLatitude : null,
                r.HasEntrance ? (decimal)r.EntranceLongitude : null);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
        catch (RpcException ex)
        {
            throw Unavailable(ex);
        }
    }

    /// <summary>
    /// Lists the staff currently on duty at a lot.
    /// </summary>
    /// <param name="lotId">The lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The active assignments of the lot.</returns>
    public async Task<IReadOnlyList<LotStaffAssignment>> GetActiveAssignmentsByLotIdAsync(Guid lotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var r = await _client.ListLotStaffAssignmentsAsync(
                new ListLotStaffAssignmentsRequest { ParkingLotId = lotId.ToString() }, cancellationToken: cancellationToken);
            return r.Assignments.Select(ToAssignment).ToList();
        }
        catch (RpcException ex)
        {
            throw Unavailable(ex);
        }
    }

    /// <summary>
    /// Gets the lot a staff member currently works at.
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The active assignment, or null when the person is not on duty anywhere.</returns>
    public async Task<LotStaffAssignment?> GetActiveByStaffIdAsync(Guid staffUserId, CancellationToken cancellationToken = default)
    {
        try
        {
            var request = new GetActiveStaffAssignmentsRequest();
            request.StaffUserIds.Add(staffUserId.ToString());
            var r = await _client.GetActiveStaffAssignmentsAsync(request, cancellationToken: cancellationToken);
            return r.Assignments.Select(ToAssignment).FirstOrDefault(a => a.StaffUserId == staffUserId);
        }
        catch (RpcException ex)
        {
            throw Unavailable(ex);
        }
    }

    /// <summary>
    /// Maps a gRPC assignment to the Workforce record.
    /// </summary>
    /// <param name="info">The gRPC assignment.</param>
    /// <returns>The mapped assignment.</returns>
    private static LotStaffAssignment ToAssignment(StaffAssignmentInfo info) =>
        new(
            Guid.Parse(info.AssignmentId),
            Guid.Parse(info.StaffUserId),
            Guid.Parse(info.ParkingLotId),
            DateTimeOffset.TryParse(info.AssignedFrom, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var from)
                ? from
                : DateTimeOffset.MinValue);

    /// <summary>
    /// Logs a failed Parking call and turns it into the service-unavailable error (HTTP 500, errorCode SERVICE_UNAVAILABLE).
    /// </summary>
    /// <param name="ex">The gRPC error.</param>
    /// <returns>The exception to throw.</returns>
    private ServiceUnavailableException Unavailable(RpcException ex)
    {
        _logger.LogWarning(ex, "Parking gRPC call failed: {Status}", ex.StatusCode);
        return new ServiceUnavailableException(ShiftMessages.ParkingUnavailable);
    }
}
