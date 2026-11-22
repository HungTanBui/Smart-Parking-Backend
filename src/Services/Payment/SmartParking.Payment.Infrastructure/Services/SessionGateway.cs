using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Shared.Grpc.Session;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// gRPC client to Session Service for the facts a cash session fee must match.
/// </summary>
public class SessionGateway : ISessionGateway
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);
    private readonly SessionGrpc.SessionGrpcClient _client;
    private readonly ILogger<SessionGateway> _logger;

    /// <summary>
    /// Initializes the gateway.
    /// </summary>
    /// <param name="client">Session gRPC client.</param>
    /// <param name="logger">Logger.</param>
    public SessionGateway(SessionGrpc.SessionGrpcClient client, ILogger<SessionGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<SessionFeeInfo?> GetSessionFeeInfoAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetSessionByIdAsync(
                new GetSessionByIdRequest { SessionId = sessionId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return Guid.TryParse(response.ParkingLotId, out var lotId)
                ? new SessionFeeInfo(lotId, (decimal)response.Fee)
                : null;
        }
        catch (RpcException ex)
        {
            // Fail closed: cash must not be recorded against a session that cannot be verified.
            _logger.LogWarning(ex, "Failed to fetch session {SessionId}", sessionId);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetLotSessionIdsAsync(Guid parkingLotId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetLotSessionIdsAsync(
                new GetLotSessionIdsRequest { ParkingLotId = parkingLotId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return response.SessionIds.ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to fetch lot session IDs for {ParkingLotId}", parkingLotId);
            return Array.Empty<string>();
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<SessionReferenceMetadata>> GetLotSessionDetailsAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetLotSessionIdsAsync(
                new GetLotSessionIdsRequest { ParkingLotId = parkingLotId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            if (response.Items.Count > 0)
            {
                return response.Items
                    .Select(i => new SessionReferenceMetadata(
                        i.SessionId,
                        i.LicensePlate,
                        i.VehicleType,
                        string.IsNullOrWhiteSpace(i.BodyType) ? null : i.BodyType,
                        i.EntryAutoAccepted,
                        i.HasReservation))
                    .ToList();
            }

            return response.SessionIds
                .Select(id => new SessionReferenceMetadata(id, string.Empty, string.Empty, null, true, false))
                .ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to fetch lot session details for {ParkingLotId}", parkingLotId);
            return Array.Empty<SessionReferenceMetadata>();
        }
    }
}
