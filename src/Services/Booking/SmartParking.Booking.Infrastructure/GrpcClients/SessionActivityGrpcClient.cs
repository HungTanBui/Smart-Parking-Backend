using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Shared.Grpc.Session;

namespace SmartParking.Booking.Infrastructure.GrpcClients;

public sealed class SessionActivityGrpcClient(
    SessionGrpc.SessionGrpcClient client,
    ILogger<SessionActivityGrpcClient> logger) : ISessionActivityClient
{
    /// <inheritdoc />
    public async Task<bool> HasActiveSessionAsync(string plateNumber, CancellationToken cancellationToken = default)
        => (await QueryAsync(plateNumber, cancellationToken)).HasActiveSession;

    /// <inheritdoc />
    public async Task<bool> IsParkedUnderReservationAsync(string plateNumber, Guid reservationId, CancellationToken cancellationToken = default)
    {
        var response = await QueryAsync(plateNumber, cancellationToken);
        return response.HasActiveSession && Guid.TryParse(response.ReservationId, out var id) && id == reservationId;
    }

    /// <summary>
    /// Batch-queries active session statuses for multiple plates in one gRPC call.
    /// </summary>
    /// <param name="plateNumbers">Collection of license plates.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary keyed by normalized plate, or <c>null</c> if remote service lacks the batch RPC.</returns>
    public async Task<IReadOnlyDictionary<string, ActiveSessionPlateInfo>?> GetActiveSessionsByPlatesAsync(
        IReadOnlyCollection<string> plateNumbers,
        CancellationToken cancellationToken = default)
    {
        var distinctPlates = plateNumbers
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (distinctPlates.Length == 0)
        {
            return new Dictionary<string, ActiveSessionPlateInfo>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var request = new GetActiveSessionsByPlatesRequest();
            request.PlateNumbers.AddRange(distinctPlates);

            var response = await client.GetActiveSessionsByPlatesAsync(
                request,
                deadline: DateTime.UtcNow.AddSeconds(3),
                cancellationToken: cancellationToken);

            var result = new Dictionary<string, ActiveSessionPlateInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in response.Items)
            {
                Guid? reservationId = Guid.TryParse(item.ReservationId, out var parsed) ? parsed : null;
                result[item.PlateNumber] = new ActiveSessionPlateInfo(item.HasActiveSession, reservationId);
            }
            return result;
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.Unimplemented)
        {
            return null;
        }
        catch (RpcException ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Session service unavailable while batch-checking active parking.");
            throw new ServiceUnavailableException("Không thể kiểm tra xe đang đỗ. Vui lòng thử lại sau.");
        }
    }

    private async Task<HasActiveSessionByPlateResponse> QueryAsync(string plateNumber, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.HasActiveSessionByPlateAsync(
                new HasActiveSessionByPlateRequest { PlateNumber = plateNumber.Trim() },
                deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellationToken);
            return response;
        }
        catch (RpcException ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Session service unavailable while checking active parking.");
            throw new ServiceUnavailableException("Không thể kiểm tra xe đang đỗ. Vui lòng thử lại sau.");
        }
    }
}
