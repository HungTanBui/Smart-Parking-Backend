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
