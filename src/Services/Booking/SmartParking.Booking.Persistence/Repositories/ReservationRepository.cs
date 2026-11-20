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

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Reservation>> GetLiveForPlateAtLotAsync(string plateNumber, Guid lotId, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        var key = StripPlateSeparators(plateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .AsNoTracking()
            .Where(r => r.ParkingLotId == lotId &&
                        r.PlateNumber.Replace("-", "").Replace(".", "").Replace(" ", "") == key &&
                        (r.Status == ReservationStatus.Pending || r.Status == ReservationStatus.Confirmed) &&
                        r.EndTime >= nowUtc)
            .OrderBy(r => r.StartTime)
            .Take(10)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Reservation?> GetActiveConfirmedForPlateAsync(string plateNumber, Guid lotId, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        // Camera plates come formatted ("51H-611.01") while customers type "51H61101": compare without separators.
        // shortcut: REPLACE on the column prevents an index seek; add a normalized plate column when volume grows.
        var key = StripPlateSeparators(plateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .Where(r => r.ParkingLotId == lotId &&
                        r.PlateNumber.Replace("-", "").Replace(".", "").Replace(" ", "") == key &&
                        r.Status == ReservationStatus.Confirmed &&
                        // Same 15-minute window as the driver's cancel cut-off, so a checked-in booking cannot be cancelled.
                        r.StartTime <= nowUtc.AddMinutes(15) &&
                        r.EndTime >= nowUtc)
            .OrderBy(r => r.StartTime)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Reservation>> GetNearForPlateAsync(string plateNumber, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        // Same separator-free comparison as GetActiveConfirmedForPlateAsync.
        var key = StripPlateSeparators(plateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .AsNoTracking()
            .Where(r => r.PlateNumber.Replace("-", "").Replace(".", "").Replace(" ", "") == key &&
                        r.Status != ReservationStatus.Cancelled &&
                        r.Status != ReservationStatus.Failed &&
                        r.StartTime <= toUtc &&
                        r.EndTime >= fromUtc)
            .OrderBy(r => r.StartTime)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> HasActiveReservationForPlateAsync(string plateNumber, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(plateNumber))
        {
            return false;
        }

        var raw = plateNumber.Trim().ToUpperInvariant();
        var normalized = raw.Replace("-", string.Empty).Replace(".", string.Empty).Replace(" ", string.Empty);

        return await _context.Reservations
            .AnyAsync(r =>
                (r.PlateNumber == raw ||
                 r.PlateNumber.Replace("-", "").Replace(".", "").Replace(" ", "") == normalized) &&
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
    public async Task<bool> HasOverlappingReservationAsync(Guid slotId, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        return await _context.Reservations
            .AnyAsync(r => r.SlotId == slotId &&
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

    /// <inheritdoc/>
    public async Task<Reservation?> FindOtherLiveOverlapAsync(Reservation self, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var key = StripPlateSeparators(self.PlateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .AsNoTracking()
            .Where(r => r.Id != self.Id &&
                        (r.SlotId == self.SlotId || r.PlateNumber.Replace("-", "").Replace(".", "").Replace(" ", "") == key) &&
                        ((r.Status == ReservationStatus.Pending && r.HoldExpiresAt > now) || r.Status == ReservationStatus.Confirmed) &&
                        r.StartTime < self.EndTime && r.EndTime > self.StartTime)
            .OrderBy(r => r.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<Reservation?> FindOverlappingReservationForPlateAsync(string plateNumber, DateTime startUtc, DateTime endUtc, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var key = StripPlateSeparators(plateNumber.Trim().ToUpperInvariant());
        return await _context.Reservations
            .AsNoTracking()
            .OrderBy(r => r.StartTime)
            .FirstOrDefaultAsync(r => r.PlateNumber.Replace("-", "").Replace(".", "").Replace(" ", "") == key &&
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

    /// <inheritdoc/>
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
        var items = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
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
                                     (plate != "" && r.PlateNumber.Replace("-", "").Replace(".", "").Replace(" ", "").Contains(plate)));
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

    private static string StripPlateSeparators(string plate) =>
        plate.Replace("-", string.Empty).Replace(".", string.Empty).Replace(" ", string.Empty);
}
