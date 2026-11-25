using System.Globalization;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Shared.Grpc.Booking;

namespace SmartParking.Parking.Infrastructure.Services;

/// <summary>
/// gRPC gateway fetching live slot-bound bookings from Booking Service for dashboard status reconciliation.
/// </summary>
public sealed class BookingLotSnapshotGrpcGateway : ILotBookingSnapshotGateway
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);
    private readonly BookingGrpc.BookingGrpcClient _client;
    private readonly ILogger<BookingLotSnapshotGrpcGateway> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="BookingLotSnapshotGrpcGateway"/>.
    /// </summary>
    /// <param name="client">Booking gRPC client.</param>
    /// <param name="logger">Logger instance.</param>
    public BookingLotSnapshotGrpcGateway(
        BookingGrpc.BookingGrpcClient client,
        ILogger<BookingLotSnapshotGrpcGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<LiveSlotBookingSnapshot>> GetLiveSlotBookingsAsync(
        Guid parkingLotId,
        DateTime asOfUtc,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetLotLiveSlotBookingsAsync(
                new GetLotLiveSlotBookingsRequest
                {
                    ParkingLotId = parkingLotId.ToString(),
                    AsOfUtc = asOfUtc.ToString("O")
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            var items = new List<LiveSlotBookingSnapshot>(response.Bookings.Count);
            foreach (var b in response.Bookings)
            {
                if (!Guid.TryParse(b.SlotId, out var slotId) || slotId == Guid.Empty)
                    continue;

                var start = ParseUtc(b.StartTimeUtc, asOfUtc);
                var end = ParseUtc(b.EndTimeUtc, asOfUtc);
                var holdExpires = ParseUtc(b.HoldExpiresAtUtc, DateTime.MinValue);

                items.Add(new LiveSlotBookingSnapshot(
                    SlotId: slotId,
                    Status: b.Status,
                    StartTimeUtc: start,
                    EndTimeUtc: end,
                    HoldExpiresAtUtc: holdExpires));
            }

            return items;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to fetch live slot bookings from Booking gRPC for lot {ParkingLotId}.", parkingLotId);
            return Array.Empty<LiveSlotBookingSnapshot>();
        }
    }

    /// <summary>
    /// Parses a UTC timestamp string from Booking gRPC, falling back cleanly when empty or malformed.
    /// </summary>
    /// <param name="value">ISO-8601 timestamp string received over gRPC.</param>
    /// <param name="fallback">Fallback UTC timestamp if parsing fails.</param>
    /// <returns>Parsed UTC <see cref="DateTime"/> or <paramref name="fallback"/>.</returns>
    private static DateTime ParseUtc(string value, DateTime fallback) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt)
            ? dt
            : fallback;
}
