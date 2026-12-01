using System.Globalization;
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
                ? new SessionFeeInfo(lotId, (decimal)response.Fee, response.CheckoutPaymentPending)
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

    /// <inheritdoc/>
    public async Task<IReadOnlyList<CompletedSessionDebtInfo>> GetCompletedSessionsWithFeeAsync(
        DateTime completedAfterUtc,
        DateTime completedBeforeUtc,
        int limit,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetCompletedSessionsWithFeeAsync(
                new GetCompletedSessionsWithFeeRequest
                {
                    CompletedAfterUtc = completedAfterUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                    CompletedBeforeUtc = completedBeforeUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                    Limit = limit
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            var results = new List<CompletedSessionDebtInfo>(response.Items.Count);
            foreach (var item in response.Items)
            {
                if (!Guid.TryParse(item.SessionId, out var sessionId) || sessionId == Guid.Empty)
                    continue;
                if (!Guid.TryParse(item.OwnerUserId, out var ownerUserId) || ownerUserId == Guid.Empty)
                    continue;
                if (item.TotalFeeVnd <= 0)
                    continue;
                if (!DateTime.TryParse(
                        item.ExitTimeUtc,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                        out var exitTimeUtc))
                {
                    continue;
                }

                var lotId = Guid.TryParse(item.ParkingLotId, out var parsedLotId) ? parsedLotId : Guid.Empty;
                results.Add(new CompletedSessionDebtInfo(
                    SessionId: sessionId,
                    SessionCode: item.SessionCode ?? string.Empty,
                    ParkingLotId: lotId,
                    OwnerUserId: ownerUserId,
                    ExitTimeUtc: exitTimeUtc,
                    TotalFeeVnd: item.TotalFeeVnd));
            }

            return results;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Failed to fetch completed sessions with fee from Session service.");
            return Array.Empty<CompletedSessionDebtInfo>();
        }
    }
}
