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

    /// <summary>Looks up the paid booking and its reserved window at the session's entry time.</summary>
    /// <param name="plate">The license plate at entry.</param>
    /// <param name="parkingLotId">The parking lot of the session.</param>
    /// <param name="entryTimeUtc">The UTC timestamp used to match the booking.</param>
    /// <param name="cancellationToken">Cancellation token for the Booking request.</param>
    /// <returns>The verified booking, or null if no match is available.</returns>
    public Task<PrepaidBookingInfo?> FindAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, CancellationToken cancellationToken = default) =>
        FindCoreAsync(plate, parkingLotId, entryTimeUtc, null, cancellationToken);

    /// <inheritdoc/>
    public Task<PrepaidBookingInfo?> FindForStayAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, DateTime untilUtc, CancellationToken cancellationToken = default) =>
        FindCoreAsync(plate, parkingLotId, entryTimeUtc, untilUtc, cancellationToken);

    /// <summary>Queries Booking for the entry time and optional stay end.</summary>
    /// <param name="plate">Entry plate.</param>
    /// <param name="parkingLotId">Parking lot.</param>
    /// <param name="entryTimeUtc">Entry time.</param>
    /// <param name="untilUtc">Optional stay end.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The booking, or null.</returns>
    private async Task<PrepaidBookingInfo?> FindCoreAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, DateTime? untilUtc, CancellationToken cancellationToken)
    {
        var result = await LookupCoreAsync(plate, parkingLotId, entryTimeUtc, untilUtc, cancellationToken);
        return result?.Status == PrepaidLookupStatus.Found ? result.Booking : null;
    }

    /// <summary>
    /// Looks up a reservation or monthly subscription directly by its identifier with tri-state outage reporting.
    /// </summary>
    /// <param name="reservationId">Linked reservation or monthly subscription identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Found booking/pass info, confirmed NotFound, or ServiceUnavailable on RPC timeout/error.</returns>
    public async Task<PrepaidBookingLookupResult?> LookupByReservationIdAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        if (reservationId == Guid.Empty)
        {
            return new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
        }

        try
        {
            var response = await _client.GetBookingByIdAsync(
                new GetBookingRequest { ReservationId = reservationId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            if (!response.Exists || !Guid.TryParse(response.ReservationId, out var parsedId))
            {
                return new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
            }

            var bookingType = !string.IsNullOrWhiteSpace(response.BookingType)
                ? response.BookingType.Trim()
                : (string.Equals(response.OrderKind, "MonthlySubscription", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(response.OrderKind, "SubscriptionOrder", StringComparison.OrdinalIgnoreCase)
                    ? "Monthly"
                    : "Hourly");
            var isMonthly = string.Equals(bookingType, "Monthly", StringComparison.OrdinalIgnoreCase);
            var status = response.Status?.Trim() ?? string.Empty;

            var validPaidStatus = isMonthly
                ? status.Equals("Active", StringComparison.OrdinalIgnoreCase) ||
                  status.Equals("Confirmed", StringComparison.OrdinalIgnoreCase) ||
                  status.Equals("Expired", StringComparison.OrdinalIgnoreCase) ||
                  status.Equals("Completed", StringComparison.OrdinalIgnoreCase)
                : status.Equals("Confirmed", StringComparison.OrdinalIgnoreCase) ||
                  status.Equals("Completed", StringComparison.OrdinalIgnoreCase);

            if (!validPaidStatus)
            {
                return new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
            }

            var info = new PrepaidBookingInfo(
                parsedId,
                response.ReservationCode,
                response.TotalAmount,
                Guid.TryParse(response.SlotId, out var slotId) ? slotId : null,
                string.IsNullOrWhiteSpace(response.SlotCode) ? null : response.SlotCode,
                bookingType,
                ParseBookingTime(response.StartTime),
                ParseBookingTime(response.EndTime),
                PaidEndTimeUtc: ParseBookingTime(response.PaidEndTime));

            return new PrepaidBookingLookupResult(PrepaidLookupStatus.Found, info);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "BookingGrpc.GetBookingById failed for ReservationId={ReservationId}; marking fee pending reconciliation.", reservationId);
            return new PrepaidBookingLookupResult(PrepaidLookupStatus.ServiceUnavailable);
        }
    }

    /// <summary>
    /// Looks up the active confirmed booking or monthly pass matching plate, lot, and entry time with tri-state outage reporting.
    /// </summary>
    /// <param name="plate">Entry license plate.</param>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="entryTimeUtc">Vehicle entry time in UTC.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Found booking/pass info, confirmed NotFound, or ServiceUnavailable on RPC timeout/error.</returns>
    public Task<PrepaidBookingLookupResult?> LookupAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, CancellationToken cancellationToken = default) =>
        LookupCoreAsync(plate, parkingLotId, entryTimeUtc, null, cancellationToken);

    /// <inheritdoc/>
    public Task<PrepaidBookingLookupResult?> LookupForStayAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, DateTime untilUtc, CancellationToken cancellationToken = default) =>
        LookupCoreAsync(plate, parkingLotId, entryTimeUtc, untilUtc, cancellationToken);

    /// <summary>
    /// Executes <c>CheckActiveBookingForCheckIn</c> gRPC lookup for an entry time and optional stay end time.
    /// </summary>
    /// <param name="plate">Entry license plate.</param>
    /// <param name="parkingLotId">Parking lot identifier.</param>
    /// <param name="entryTimeUtc">Vehicle entry time in UTC.</param>
    /// <param name="untilUtc">Optional stay end time in UTC for overlapping-booking check.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Found booking/pass info, confirmed NotFound, or ServiceUnavailable on RPC timeout/error.</returns>
    private async Task<PrepaidBookingLookupResult?> LookupCoreAsync(string plate, Guid parkingLotId, DateTime entryTimeUtc, DateTime? untilUtc, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(plate) || parkingLotId == Guid.Empty)
        {
            return new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
        }

        try
        {
            var response = await _client.CheckActiveBookingForCheckInAsync(
                new CheckActiveBookingRequest
                {
                    PlateNumber = plate,
                    ParkingLotId = parkingLotId.ToString(),
                    AtUtc = DateTime.SpecifyKind(entryTimeUtc, DateTimeKind.Utc).ToString("o"),
                    UntilUtc = untilUtc.HasValue ? DateTime.SpecifyKind(untilUtc.Value, DateTimeKind.Utc).ToString("o") : string.Empty
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            if (!response.HasActiveBooking || !Guid.TryParse(response.ReservationId, out var reservationId))
            {
                return new PrepaidBookingLookupResult(PrepaidLookupStatus.NotFound);
            }

            var info = new PrepaidBookingInfo(
                reservationId,
                response.ReservationCode,
                response.TotalAmount,
                Guid.TryParse(response.SlotId, out var slotId) ? slotId : null,
                string.IsNullOrWhiteSpace(response.SlotCode) ? null : response.SlotCode,
                string.IsNullOrWhiteSpace(response.BookingType) ? "Hourly" : response.BookingType,
                ParseBookingTime(response.StartTime),
                ParseBookingTime(response.EndTime),
                response.SegmentedPricing,
                ParseBookingTime(response.PaidEndTime));

            return new PrepaidBookingLookupResult(PrepaidLookupStatus.Found, info);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "BookingGrpc.CheckActiveBookingForCheckIn failed for Lot={LotId}; marking lookup unavailable.", parkingLotId);
            return new PrepaidBookingLookupResult(PrepaidLookupStatus.ServiceUnavailable);
        }
    }

    /// <summary>Reads a UTC booking-window timestamp from the gRPC response.</summary>
    /// <param name="value">The timestamp supplied by Booking.</param>
    /// <returns>The UTC time when valid, otherwise null.</returns>
    private static DateTime? ParseBookingTime(string value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc)
            ? utc
            : null;

    /// <inheritdoc/>
    public async Task<string?> ExplainNoBookingAsync(string plate, Guid parkingLotId, DateTime atUtc, CancellationToken cancellationToken = default)
    {
        var detail = await ExplainNoBookingDetailAsync(plate, parkingLotId, atUtc, cancellationToken);
        return string.IsNullOrWhiteSpace(detail?.Message) ? null : detail.Message;
    }

    /// <summary>
    /// Calls Booking Service to explain why a plate cannot use a booking upon entry and returns both reason code and message.
    /// </summary>
    /// <param name="plate">Entry license plate.</param>
    /// <param name="parkingLotId">Target parking lot identifier.</param>
    /// <param name="atUtc">Arrival timestamp in UTC.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Structured explanation with reason and message, or <c>null</c> when unavailable or no booking applies.</returns>
    public async Task<NoBookingExplanation?> ExplainNoBookingDetailAsync(string plate, Guid parkingLotId, DateTime atUtc, CancellationToken cancellationToken = default)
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
            if (string.IsNullOrWhiteSpace(response.Message))
            {
                return new NoBookingExplanation(response.Reason ?? string.Empty, string.Empty);
            }

            return new NoBookingExplanation(
                response.Reason ?? string.Empty,
                response.Message,
                ReservationId: Guid.TryParse(response.ReservationId, out var earlyResId) ? earlyResId : null,
                ReservationCode: string.IsNullOrWhiteSpace(response.ReservationCode) ? null : response.ReservationCode,
                SlotId: Guid.TryParse(response.SlotId, out var earlySlotId) ? earlySlotId : null,
                SlotCode: string.IsNullOrWhiteSpace(response.SlotCode) ? null : response.SlotCode,
                BookingType: string.IsNullOrWhiteSpace(response.BookingType) ? null : response.BookingType,
                StartTimeUtc: ParseBookingTime(response.StartTime));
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
        await CompleteReservationWithOutcomeAsync(reservationId, sessionId, cancellationToken);
    }

    /// <summary>
    /// Notifies Booking Service to complete the single-stay reservation consumed at check-out and reports transient failures.
    /// </summary>
    /// <param name="reservationId">Reservation identifier.</param>
    /// <param name="sessionId">Consuming session identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Structured completion outcome.</returns>
    public async Task<BookingCompletionResult?> CompleteReservationWithOutcomeAsync(Guid reservationId, Guid sessionId, CancellationToken cancellationToken = default)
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
                return new BookingCompletionResult(false, false, response.Message);
            }

            return new BookingCompletionResult(true, false, response.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The vehicle already left; report transient failure so the outbox worker retries cleanly.
            _logger.LogWarning(ex, "BookingGrpc.CompleteReservation failed for Reservation={ReservationId} Session={SessionId}.", reservationId, sessionId);
            return new BookingCompletionResult(false, true, ex.Message);
        }
    }
}
