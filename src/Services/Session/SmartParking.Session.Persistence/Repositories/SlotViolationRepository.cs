using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Persistence.Context;

namespace SmartParking.Session.Persistence.Repositories;

/// <summary>EF Core repository implementation for <see cref="SlotViolationRecord"/>.</summary>
public class SlotViolationRepository : ISlotViolationRepository
{
    private readonly SessionDbContext _context;

    /// <summary>Initializes a new instance of <see cref="SlotViolationRepository"/>.</summary>
    public SlotViolationRepository(SessionDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<SlotViolationRecord?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.SlotViolationRecords
            .Include(x => x.Session)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> HasPendingRelocationForSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        return await _context.SlotViolationRecords
            .AsNoTracking()
            .AnyAsync(x => x.SessionId == sessionId && x.Status == ViolationRelocationStatus.PendingRelocation, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> HasPendingSlotReleaseAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        _context.SlotViolationRecords.AsNoTracking().AnyAsync(
            x => x.SessionId == sessionId && x.Status == ViolationRelocationStatus.PendingSlotRelease, cancellationToken);

    /// <inheritdoc />
    public async Task<bool> HasActiveOrRelocatedViolationAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        return await _context.SlotViolationRecords
            .AsNoTracking()
            .AnyAsync(
                x => x.SessionId == sessionId &&
                     (x.Status == ViolationRelocationStatus.PendingRelocation ||
                      x.Status == ViolationRelocationStatus.Relocated),
                cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SlotViolationRecord>> ListPendingBySessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        // Omit Include(Session) so checkout handlers that already track the session do not encounter duplicate-tracking errors.
        return await _context.SlotViolationRecords
            .Where(x => x.SessionId == sessionId && x.Status == ViolationRelocationStatus.PendingRelocation)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SlotViolationRecord>> ListByLotAsync(
        Guid parkingLotId,
        ViolationRelocationStatus? status = null,
        CancellationToken cancellationToken = default) =>
        ListByLotAsync(parkingLotId, status, type: null, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<SlotViolationRecord>> ListByLotAsync(
        Guid parkingLotId,
        ViolationRelocationStatus? status,
        ViolationType? type,
        CancellationToken cancellationToken = default)
    {
        var query = _context.SlotViolationRecords
            .AsNoTracking()
            .Include(x => x.Session)
            .Where(x => x.ParkingLotId == parkingLotId);

        if (status.HasValue)
        {
            query = query.Where(x => x.Status == status.Value);
        }

        if (type.HasValue)
        {
            query = query.Where(x => x.Type == type.Value);
        }

        return await query
            .OrderByDescending(x => x.ReportedAtUtc)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SlotViolationRecord>> ListBySessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        return await _context.SlotViolationRecords
            .AsNoTracking()
            .Include(x => x.Session)
            .Where(x => x.SessionId == sessionId)
            .OrderByDescending(x => x.ReportedAtUtc)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task AddAsync(SlotViolationRecord record, CancellationToken cancellationToken = default)
    {
        await _context.SlotViolationRecords.AddAsync(record, cancellationToken);
    }

    /// <inheritdoc />
    public Task UpdateAsync(SlotViolationRecord record, CancellationToken cancellationToken = default)
    {
        _context.SlotViolationRecords.Update(record);
        return Task.CompletedTask;
    }
}
