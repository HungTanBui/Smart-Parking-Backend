using System.Globalization;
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

            return new PrepaidBookingInfo(reservationId, response.ReservationCode, response.TotalAmount,
                Guid.TryParse(response.SlotId, out var slotId) ? slotId : null,
                IsMonthly: string.Equals(response.BookingType, "Monthly", StringComparison.OrdinalIgnoreCase),
                ValidUntilUtc: DateTime.TryParse(response.EndTime, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var endsAt) ? endsAt : null,
                SlotCode: string.IsNullOrWhiteSpace(response.SlotCode) ? null : response.SlotCode);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Never block the exit gate on Booking: fall back to the full fee and leave a trace for reconciliation.
            _logger.LogWarning(ex, "BookingGrpc.CheckActiveBookingForCheckIn failed for Lot={LotId}; charging the full fee.", parkingLotId);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<string?> ExplainNoBookingAsync(string plate, Guid parkingLotId, DateTime atUtc, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(plate) || parkingLotId == Guid.Empty)
        {
            return null;
        }

        try
        {
            var response = await _client.ExplainNoBookingForEntryAsync(
                new CheckActiveBookingRequest
                {
                    PlateNumber = plate,
                    ParkingLotId = parkingLotId.ToString(),
                    AtUtc = DateTime.SpecifyKind(atUtc, DateTimeKind.Utc).ToString("o")
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);
            return string.IsNullOrWhiteSpace(response.Message) ? null : response.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Only a hint for the staff: the gate goes on as a walk-in.
            _logger.LogWarning(ex, "BookingGrpc.ExplainNoBookingForEntry failed for Lot={LotId}.", parkingLotId);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task CompleteReservationAsync(Guid reservationId, Guid sessionId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.CompleteReservationAsync(
                new CompleteReservationRequest { ReservationId = reservationId.ToString(), SessionId = sessionId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            if (!response.Success)
            {
                _logger.LogWarning("Booking refused to complete Reservation={ReservationId} for Session={SessionId}: {Message}", reservationId, sessionId, response.Message);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The vehicle already left; leave a trace so the booking can be completed by reconciliation.
            _logger.LogWarning(ex, "BookingGrpc.CompleteReservation failed for Reservation={ReservationId} Session={SessionId}.", reservationId, sessionId);
        }
    }
}
