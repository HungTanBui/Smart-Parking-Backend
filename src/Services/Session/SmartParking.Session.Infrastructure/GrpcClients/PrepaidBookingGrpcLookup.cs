using Microsoft.Extensions.Logging;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Session.Infrastructure.GrpcClients;

/// <summary>
/// Calls Booking's CheckActiveBookingForCheckIn rpc with the session's entry time.
/// </summary>
public class PrepaidBookingGrpcLookup : IPrepaidBookingLookup
{
    /// <summary>The exit gate waits at most this long; after that the full fee is charged as before.</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(2);

    private readonly BookingGrpc.BookingGrpcClient _client;
    private readonly ILogger<PrepaidBookingGrpcLookup> _logger;

    /// <summary>
    /// Creates the lookup.
    /// </summary>
    /// <param name="client">Booking gRPC client.</param>
    /// <param name="logger">Logger.</param>
    public PrepaidBookingGrpcLookup(BookingGrpc.BookingGrpcClient client, ILogger<PrepaidBookingGrpcLookup> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<PrepaidBookingInfo?> FindAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(plate) || parkingLotId == Guid.Empty)
        {
            return null;
        }

        try
        {
            var response = await _client.CheckActiveBookingForCheckInAsync(
                new CheckActiveBookingRequest
                {
                    PlateNumber = plate,
                    ParkingLotId = parkingLotId.ToString(),
                    AtUtc = DateTime.SpecifyKind(entryTimeUtc, DateTimeKind.Utc).ToString("o")
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            if (!response.HasActiveBooking || !Guid.TryParse(response.ReservationId, out var reservationId))
            {
                return null;
            }

            return new PrepaidBookingInfo(reservationId, response.ReservationCode, response.TotalAmount);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Never block the exit gate on Booking: fall back to the full fee and leave a trace for reconciliation.
            _logger.LogWarning(ex, "BookingGrpc.CheckActiveBookingForCheckIn failed for Lot={LotId}; charging the full fee.", parkingLotId);
            return null;
        }
    }
}
