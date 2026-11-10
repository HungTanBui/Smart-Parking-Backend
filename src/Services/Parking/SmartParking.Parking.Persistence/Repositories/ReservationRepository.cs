using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;
using SmartParking.Parking.Infrastructure.Persistence.Sagas;

namespace SmartParking.Parking.Infrastructure.Persistence.Repositories;

/// <summary>
/// Cài đặt Repository lưu trữ và truy vấn thực thể <see cref="Reservation"/> sử dụng EF Core.
/// </summary>
public class ReservationRepository : IReservationRepository
{
    private readonly ParkingDbContext _context;

    public ReservationRepository(ParkingDbContext context)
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
            .Include(r => r.ParkingLot)
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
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
    public async Task<bool> IsPaymentRefundStartedAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        return await _context.BookingPaymentStates
            .AnyAsync(s => s.CorrelationId == reservationId &&
                           (s.CurrentState == BookingPaymentState.RefundPendingState || s.CurrentState == BookingPaymentState.RefundedState),
                      cancellationToken);
    }
}

