using Microsoft.EntityFrameworkCore;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Persistence.Context;

namespace SmartParking.Booking.Persistence.Repositories;

/// <summary>
/// Entity Framework Core implementation of <see cref="IReservationExtensionRepository"/>.
/// </summary>
public class ReservationExtensionRepository : IReservationExtensionRepository
{
    private readonly BookingDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="ReservationExtensionRepository"/>.
    /// </summary>
    /// <param name="context">The Booking database context.</param>
    public ReservationExtensionRepository(BookingDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc/>
    public async Task<ReservationExtension?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ReservationExtensions
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<ReservationExtension?> GetByIdWithReservationAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.ReservationExtensions
            .AsNoTracking()
            .Include(e => e.Reservation)
            .FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> HasAwaitingPaymentAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        return await _context.ReservationExtensions
            .AsNoTracking()
            .AnyAsync(
                e => e.ReservationId == reservationId && e.Status == ReservationExtensionStatus.AwaitingPayment,
                cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ReservationExtension>> GetAwaitingPaymentAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        return await _context.ReservationExtensions
            .AsNoTracking()
            .Where(e => e.ReservationId == reservationId && e.Status == ReservationExtensionStatus.AwaitingPayment)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> TrySwitchToPayAtExitAsync(Guid extensionId, CancellationToken cancellationToken = default)
    {
        var changed = await _context.ReservationExtensions
            .Where(e => e.Id == extensionId && e.Status == ReservationExtensionStatus.AwaitingPayment)
            .ExecuteUpdateAsync(set => set.SetProperty(e => e.Status, ReservationExtensionStatus.PayAtExit), cancellationToken);
        return changed > 0;
    }

    /// <inheritdoc/>
    public async Task<bool> TryMarkPaidAsync(Guid extensionId, Guid? paymentTransactionId, DateTime paidAtUtc, CancellationToken cancellationToken = default)
    {
        var paidAt = DateTime.SpecifyKind(paidAtUtc, DateTimeKind.Utc);
        var changed = await _context.ReservationExtensions
            .Where(e => e.Id == extensionId && e.Status == ReservationExtensionStatus.AwaitingPayment)
            .ExecuteUpdateAsync(set => set
                .SetProperty(e => e.Status, ReservationExtensionStatus.Paid)
                .SetProperty(e => e.PaymentTransactionId, paymentTransactionId)
                .SetProperty(e => e.PaidAt, (DateTime?)paidAt), cancellationToken);
        return changed > 0;
    }

    /// <inheritdoc/>
    public async Task<long> GetPaidAmountSumAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        return await _context.ReservationExtensions
            .AsNoTracking()
            .Where(e => e.ReservationId == reservationId && e.Status == ReservationExtensionStatus.Paid)
            .SumAsync(e => (long?)e.AmountVnd, cancellationToken) ?? 0L;
    }

    /// <inheritdoc/>
    public async Task<DateTime?> GetPaidWindowEndAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        return await _context.ReservationExtensions
            .AsNoTracking()
            .Where(e => e.ReservationId == reservationId && e.Status != ReservationExtensionStatus.Paid)
            .MinAsync(e => (DateTime?)e.OldEndTime, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> GetIdsByReservationAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        return await _context.ReservationExtensions
            .AsNoTracking()
            .Where(e => e.ReservationId == reservationId)
            .OrderBy(e => e.CreatedAt)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task AddAsync(ReservationExtension extension, CancellationToken cancellationToken = default)
    {
        await _context.ReservationExtensions.AddAsync(extension, cancellationToken);
    }

    /// <inheritdoc/>
    public void Update(ReservationExtension extension)
    {
        _context.ReservationExtensions.Update(extension);
    }
}
