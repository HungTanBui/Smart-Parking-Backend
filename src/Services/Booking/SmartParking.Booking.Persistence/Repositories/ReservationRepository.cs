using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Persistence.Context;

namespace SmartParking.Booking.Persistence.Repositories;

/// <summary>
/// Entity Framework Core implementation of <see cref="IReservationRepository"/>.
/// </summary>
public class ReservationRepository : IReservationRepository
{
    private readonly BookingDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="ReservationRepository"/>.
    /// </summary>
    /// <param name="context">The database context.</param>
    public ReservationRepository(BookingDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc/>
    public async Task<Reservation?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.Reservations
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Reservation?> GetByCodeAsync(string reservationCode, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reservationCode)) return null;

        var normalizedCode = reservationCode.Trim().ToUpperInvariant();
        return await _context.Reservations
            .FirstOrDefaultAsync(r => r.ReservationCode == normalizedCode, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Reservation?> GetActiveByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        return await _context.Reservations
            .Where(r => r.UserId == userId &&
                ((r.Status == ReservationStatus.Pending && r.HoldExpiresAt > now) ||
                 r.Status == ReservationStatus.Confirmed))
            .OrderByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves active or pending reservations matching a plate at a parking lot using the indexed normalized plate column.
    /// </summary>
    /// <param name="plateNumber">Raw or formatted vehicle plate number.</param>
    /// <param name="lotId">Target parking lot identifier.</param>
    /// <param name="nowUtc">Reference UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Up to 10 upcoming live reservations ordered by start time.</returns>
    public async Task<IReadOnlyList<Reservation>> GetLiveForPlateAtLotAsync(string plateNumber, Guid lotId, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        var key = StripPlateSeparators(plateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .AsNoTracking()
            .Where(r => r.ParkingLotId == lotId &&
                        EF.Property<string>(r, "NormalizedPlateNumber") == key &&
                        (r.Status == ReservationStatus.Pending || r.Status == ReservationStatus.Confirmed) &&
                        r.EndTime >= nowUtc)
            .OrderBy(r => r.StartTime)
            .Take(10)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves the active confirmed reservation matching a plate at check-in using the indexed normalized plate column.
    /// </summary>
    /// <param name="plateNumber">Detected or typed vehicle plate number.</param>
    /// <param name="lotId">Target parking lot identifier.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The earliest matching confirmed reservation, or <c>null</c>.</returns>
    public async Task<Reservation?> GetActiveConfirmedForPlateAsync(string plateNumber, Guid lotId, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        var key = StripPlateSeparators(plateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .Where(r => r.ParkingLotId == lotId &&
                        EF.Property<string>(r, "NormalizedPlateNumber") == key &&
                        r.Status == ReservationStatus.Confirmed &&
                        // Same 15-minute window as the driver's cancel cut-off, so a checked-in booking cannot be cancelled.
                        r.StartTime <= nowUtc.AddMinutes(15) &&
                        r.EndTime >= nowUtc)
            .OrderBy(r => r.StartTime)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Retrieves a confirmed reservation overlapping the given time range for a plate at a parking lot.
    /// </summary>
    /// <param name="plateNumber">Vehicle plate number.</param>
    /// <param name="lotId">Target parking lot identifier.</param>
    /// <param name="fromUtc">Window start in UTC.</param>
    /// <param name="toUtc">Window end in UTC.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The matching confirmed reservation, or <c>null</c>.</returns>
    public async Task<Reservation?> GetConfirmedOverlappingForPlateAsync(string plateNumber, Guid lotId, DateTime fromUtc, DateTime toUtc, CancellationToken ct = default)
    {
        var key = StripPlateSeparators(plateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .Where(r => r.ParkingLotId == lotId &&
                        EF.Property<string>(r, "NormalizedPlateNumber") == key &&
                        r.Status == ReservationStatus.Confirmed &&
                        r.StartTime <= toUtc && r.EndTime >= fromUtc)
            .OrderBy(r => r.StartTime)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// Retrieves non-cancelled reservations for a plate intersecting the specified UTC window.
    /// </summary>
    /// <param name="plateNumber">Vehicle plate number.</param>
    /// <param name="fromUtc">Window start in UTC.</param>
    /// <param name="toUtc">Window end in UTC.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching reservations ordered by start time.</returns>
    public async Task<IReadOnlyList<Reservation>> GetNearForPlateAsync(string plateNumber, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        var key = StripPlateSeparators(plateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .AsNoTracking()
            .Where(r => EF.Property<string>(r, "NormalizedPlateNumber") == key &&
                        r.Status != ReservationStatus.Cancelled &&
                        r.Status != ReservationStatus.Failed &&
                        r.StartTime <= toUtc &&
                        r.EndTime >= fromUtc)
            .OrderBy(r => r.StartTime)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Checks whether a vehicle plate has any active pending or confirmed reservation at <paramref name="nowUtc"/>.
    /// </summary>
    /// <param name="plateNumber">Vehicle plate number.</param>
    /// <param name="nowUtc">Reference UTC timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if an active reservation exists; otherwise <c>false</c>.</returns>
    public async Task<bool> HasActiveReservationForPlateAsync(string plateNumber, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(plateNumber))
        {
            return false;
        }

        var normalized = StripPlateSeparators(plateNumber.Trim().ToUpperInvariant());

        return await _context.Reservations
            .AnyAsync(r =>
                EF.Property<string>(r, "NormalizedPlateNumber") == normalized &&
                ((r.Status == ReservationStatus.Pending && r.HoldExpiresAt > nowUtc) ||
                 (r.Status == ReservationStatus.Confirmed && r.EndTime >= nowUtc)),
                cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> HasActivePendingReservationAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        return await _context.Reservations
            .AnyAsync(r => r.UserId == userId &&
                           r.Status == ReservationStatus.Pending &&
                           r.HoldExpiresAt > now, cancellationToken);
    }

    /// <inheritdoc/>
    public Task<bool> HasOverlappingReservationAsync(Guid slotId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default) =>
        HasOverlappingReservationAsync(slotId, startUtc, endUtc, excludeReservationId: null, cancellationToken);

    /// <inheritdoc/>
    public async Task<bool> HasOverlappingReservationAsync(
        Guid slotId,
        DateTime startUtc,
        DateTime endUtc,
        Guid? excludeReservationId,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        return await _context.Reservations
            .AsNoTracking()
            .AnyAsync(r => r.SlotId == slotId &&
                           (!excludeReservationId.HasValue || r.Id != excludeReservationId.Value) &&
                           ((r.Status == ReservationStatus.Pending && r.HoldExpiresAt > now) ||
                            r.Status == ReservationStatus.Confirmed) &&
                           r.StartTime < endUtc && r.EndTime > startUtc, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Reservation?> GetLivePendingByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        return await _context.Reservations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.UserId == userId && r.Status == ReservationStatus.Pending && r.HoldExpiresAt > now, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Reservation>> GetLapsedPendingByUserIdAsync(Guid userId, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        return await _context.Reservations
            .Where(r => r.UserId == userId && r.Status == ReservationStatus.Pending && r.HoldExpiresAt <= nowUtc)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> HasLapsedPendingReservationAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        return await _context.Reservations
            .AnyAsync(r => r.UserId == userId && r.Status == ReservationStatus.Pending && r.HoldExpiresAt <= now, cancellationToken);
    }

    /// <summary>
    /// Finds another live reservation overlapping the target reservation by slot or normalized plate number.
    /// </summary>
    /// <param name="self">Candidate reservation being validated.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The earliest overlapping reservation, or <c>null</c>.</returns>
    public async Task<Reservation?> FindOtherLiveOverlapAsync(Reservation self, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var key = StripPlateSeparators(self.PlateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .AsNoTracking()
            .Where(r => r.Id != self.Id &&
                        (r.SlotId == self.SlotId || EF.Property<string>(r, "NormalizedPlateNumber") == key) &&
                        ((r.Status == ReservationStatus.Pending && r.HoldExpiresAt > now) || r.Status == ReservationStatus.Confirmed) &&
                        r.StartTime < self.EndTime && r.EndTime > self.StartTime)
            .OrderBy(r => r.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Finds the earliest live reservation overlapping the specified interval for a vehicle plate.
    /// </summary>
    /// <param name="plateNumber">Vehicle plate number.</param>
    /// <param name="startUtc">Interval start in UTC.</param>
    /// <param name="endUtc">Interval end in UTC.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The overlapping reservation, or <c>null</c>.</returns>
    public async Task<Reservation?> FindOverlappingReservationForPlateAsync(string plateNumber, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var key = StripPlateSeparators(plateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .AsNoTracking()
            .OrderBy(r => r.StartTime)
            .FirstOrDefaultAsync(r => EF.Property<string>(r, "NormalizedPlateNumber") == key &&
                           ((r.Status == ReservationStatus.Pending && r.HoldExpiresAt > now) ||
                            r.Status == ReservationStatus.Confirmed) &&
                           r.StartTime < endUtc && r.EndTime > startUtc, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlySet<Guid>> GetBusySlotIdsAsync(Guid lotId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var ids = await _context.Reservations
            .AsNoTracking()
            .Where(r => r.ParkingLotId == lotId &&
                        ((r.Status == ReservationStatus.Pending && r.HoldExpiresAt > now) ||
                         r.Status == ReservationStatus.Confirmed) &&
                        r.StartTime < endUtc && r.EndTime > startUtc)
            .Select(r => r.SlotId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return ids.ToHashSet();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<(string SlotCode, DateTime StartTime, DateTime EndTime)>> GetActiveIntervalsByLotAsync(
        Guid lotId,
        DateTime fromUtc,
        DateTime toUtc,
        string? slotCode = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var query = _context.Reservations
            .AsNoTracking()
            .Where(r => r.ParkingLotId == lotId &&
                        // Only confirmed bookings and non-expired 15-minute payment holds block the slot schedule
                        ((r.Status == ReservationStatus.Pending && r.HoldExpiresAt > now) ||
                         r.Status == ReservationStatus.Confirmed) &&
                        // Half-open interval overlap [StartTime, EndTime) vs [fromUtc, toUtc)
                        r.StartTime < toUtc && r.EndTime > fromUtc);

        if (!string.IsNullOrWhiteSpace(slotCode))
        {
            var normalizedSlotCode = slotCode.Trim().ToUpperInvariant();
            query = query.Where(r => r.SlotCode == normalizedSlotCode);
        }

        var rows = await query
            .OrderBy(r => r.StartTime)
            .ThenBy(r => r.SlotCode)
            .Select(r => new { r.SlotCode, r.StartTime, r.EndTime })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => (r.SlotCode, r.StartTime, r.EndTime))
            .ToList();
    }

    /// <summary>
    /// Retrieves one page of a user's reservations filtered by database enum status and keyword search.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="status">Optional database enum status filter.</param>
    /// <param name="search">Optional keyword search.</param>
    /// <param name="page">1-based page number.</param>
    /// <param name="pageSize">Items per page.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged reservation entities and total matching count.</returns>
    public async Task<(IReadOnlyList<Reservation> Items, int TotalCount)> GetPagedByUserAsync(
        Guid userId, ReservationStatus? status, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = _context.Reservations.AsNoTracking().Where(r => r.UserId == userId);
        if (status.HasValue)
        {
            query = query.Where(r => r.Status == status.Value);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(r => r.ReservationCode.Contains(term) || r.PlateNumber.Contains(term) || r.SlotCode.Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);
        var offset = (long)(page - 1) * pageSize;
        if (total == 0 || offset >= total)
        {
            return (Array.Empty<Reservation>(), total);
        }

        var items = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((int)offset)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    /// <summary>Reads a page of reservations scoped to a parking lot before pagination.</summary>
    /// <param name="lotId">Parking lot identifier.</param>
    /// <param name="search">Optional reservation code, plate, or slot fragment.</param>
    /// <param name="page">The one-based page number.</param>
    /// <param name="pageSize">The maximum number of rows to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The matching page and the total number of matches.</returns>
    public async Task<(IReadOnlyList<Reservation> Items, int TotalCount)> GetPagedByLotAsync(
        Guid lotId, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = _context.Reservations.AsNoTracking().Where(r => r.ParkingLotId == lotId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            var plate = StripPlateSeparators(term);
            query = query.Where(r => r.ReservationCode.Contains(term) ||
                                     r.SlotCode.Contains(term) ||
                                     (plate != "" && EF.Property<string>(r, "NormalizedPlateNumber").Contains(plate)));
        }

        var total = await query.CountAsync(cancellationToken);
        var offset = (long)(page - 1) * pageSize;
        if (offset >= total) return ([], total);

        var items = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    /// <summary>
    /// Retrieves one page of a user's booking history filtered by the 5 effective UI lifecycle states and keyword search.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="lifecycleStatus">Normalized lifecycle filter (<c>pending_payment</c>, <c>confirmed</c>, <c>active</c>, <c>expired</c>, <c>cancelled</c>, or <c>all</c>/null).</param>
    /// <param name="search">Optional keyword matched against reservation code, plate, slot code, or parking lot name.</param>
    /// <param name="page">1-based page number.</param>
    /// <param name="pageSize">Items per page.</param>
    /// <param name="nowUtc">Reference UTC timestamp for time-derived states.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paged reservation entities and total matching count.</returns>
    public async Task<(IReadOnlyList<Reservation> Items, int TotalCount)> GetHistoryPagedByUserAsync(
        Guid userId,
        string? lifecycleStatus,
        string? search,
        int page,
        int pageSize,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var query = BuildHistoryBaseQuery(userId, search);
        query = ApplyLifecycleStatusFilter(query, lifecycleStatus, nowUtc);

        var total = await query.CountAsync(cancellationToken);
        var offset = (long)(page - 1) * pageSize;
        if (total == 0 || offset >= total)
        {
            return (Array.Empty<Reservation>(), total);
        }

        var items = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((int)offset)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    /// <summary>
    /// Computes aggregated counts across all 5 effective UI lifecycle states for a user's booking history.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="search">Optional keyword filter matching the same fields as history listing.</param>
    /// <param name="nowUtc">Reference UTC timestamp for time-derived states.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Aggregated counts per lifecycle state.</returns>
    public async Task<ReservationHistorySummary> GetHistorySummaryByUserAsync(
        Guid userId,
        string? search,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var query = BuildHistoryBaseQuery(userId, search);

        var summary = await query
            .GroupBy(_ => 1)
            .Select(g => new ReservationHistorySummary(
                g.Count(),
                g.Sum(r => r.Status == ReservationStatus.Pending && r.HoldExpiresAt > nowUtc ? 1 : 0),
                g.Sum(r => r.Status == ReservationStatus.Confirmed && r.EndTime >= nowUtc ? 1 : 0),
                0,
                g.Sum(r => (r.Status == ReservationStatus.Confirmed && r.EndTime < nowUtc) || r.Status == ReservationStatus.Completed ? 1 : 0),
                g.Sum(r => r.Status == ReservationStatus.Cancelled || r.Status == ReservationStatus.Expired || (r.Status == ReservationStatus.Pending && r.HoldExpiresAt <= nowUtc) ? 1 : 0)))
            .FirstOrDefaultAsync(cancellationToken);

        return summary ?? new ReservationHistorySummary(0, 0, 0, 0, 0, 0);
    }

    /// <summary>
    /// Builds the base user booking history query with optional search filtering across code, normalized plate, slot, and lot name.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="search">Optional search keyword.</param>
    /// <returns>Configured <see cref="IQueryable{Reservation}"/>.</returns>
    private IQueryable<Reservation> BuildHistoryBaseQuery(Guid userId, string? search)
    {
        var query = _context.Reservations
            .AsNoTracking()
            .Where(r => r.UserId == userId && r.Status != ReservationStatus.Failed);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var compactPlate = StripPlateSeparators(term).ToUpperInvariant();
            query = query.Where(r =>
                r.ReservationCode.Contains(term) ||
                r.PlateNumber.Contains(term) ||
                (compactPlate.Length > 0 && EF.Property<string>(r, "NormalizedPlateNumber").Contains(compactPlate)) ||
                r.SlotCode.Contains(term) ||
                (r.ParkingLotName != null && r.ParkingLotName.Contains(term)));
        }

        return query;
    }

    private static IQueryable<Reservation> ApplyLifecycleStatusFilter(
        IQueryable<Reservation> query,
        string? lifecycleStatus,
        DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(lifecycleStatus) ||
            string.Equals(lifecycleStatus, "all", StringComparison.OrdinalIgnoreCase))
        {
            return query;
        }

        return lifecycleStatus.Trim().ToLowerInvariant() switch
        {
            "pending" or "pending_payment" or "payment_pending" or "pendingpayment" or "paymentpending" => query.Where(r =>
                r.Status == ReservationStatus.Pending && r.HoldExpiresAt > nowUtc),
            "confirmed" or "parking_pending" or "parkingpending" => query.Where(r =>
                r.Status == ReservationStatus.Confirmed && r.EndTime >= nowUtc),
            "active" => query.Where(r =>
                r.Status == ReservationStatus.Confirmed && r.EndTime >= nowUtc),
            "expired" => query.Where(r =>
                (r.Status == ReservationStatus.Confirmed && r.EndTime < nowUtc) ||
                r.Status == ReservationStatus.Completed),
            "cancelled" or "canceled" => query.Where(r =>
                r.Status == ReservationStatus.Cancelled ||
                r.Status == ReservationStatus.Expired ||
                (r.Status == ReservationStatus.Pending && r.HoldExpiresAt <= nowUtc)),
            "completed" => query.Where(r => r.Status == ReservationStatus.Completed),
            _ => query
        };
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Reservation>> GetConfirmedStartingBetweenAsync(DateTime fromUtc, DateTime toUtc, int limit = 100, CancellationToken cancellationToken = default)
    {
        return await _context.Reservations
            .AsNoTracking()
            .Where(r => r.Status == ReservationStatus.Confirmed && r.StartTime <= toUtc && r.EndTime > fromUtc)
            .OrderBy(r => r.StartTime)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Reservation>> GetExpiredPendingReservationsAsync(
        DateTime nowUtc,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        return await _context.Reservations
            .Where(r => r.Status == ReservationStatus.Pending && r.HoldExpiresAt <= nowUtc)
            .OrderBy(r => r.HoldExpiresAt)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task AddAsync(Reservation reservation, CancellationToken cancellationToken = default)
    {
        await _context.Reservations.AddAsync(reservation, cancellationToken);
    }

    /// <inheritdoc/>
    public void Update(Reservation reservation)
    {
        _context.Reservations.Update(reservation);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Reservation>> GetLiveSlotBookingsByLotAsync(
        Guid parkingLotId,
        DateTime asOfUtc,
        CancellationToken cancellationToken = default)
    {
        return await _context.Reservations
            .AsNoTracking()
            .Where(r => r.ParkingLotId == parkingLotId
                && r.SlotId != Guid.Empty
                && r.EndTime > asOfUtc
                && (r.Status == ReservationStatus.Confirmed
                    || (r.Status == ReservationStatus.Pending && r.HoldExpiresAt > asOfUtc)))
            .OrderBy(r => r.StartTime)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<LotReservationReferenceMetadata>> GetReservationReferenceMetadataByLotAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken = default)
    {
        var rows = await _context.Reservations
            .AsNoTracking()
            .Where(r => r.ParkingLotId == parkingLotId)
            .Select(r => new
            {
                r.Id,
                r.PlateNumber,
                r.VehicleType,
                r.BookingType,
            })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.Id)
            .Select(g =>
            {
                var first = g.First();
                return new LotReservationReferenceMetadata(first.Id, first.PlateNumber, first.VehicleType, first.BookingType);
            })
            .ToList();
    }

    private static string StripPlateSeparators(string plate) =>
        plate.Replace("-", string.Empty).Replace(".", string.Empty).Replace(" ", string.Empty);
}
