using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

public class AttendancePeriodLockRepository : IAttendancePeriodLockRepository
{
    private readonly WorkforceDbContext _context;

    /// <summary>Initializes an attendance period lock repository.</summary>
    /// <param name="context">The parking database context.</param>
    public AttendancePeriodLockRepository(WorkforceDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AttendancePeriodLock>> GetByLotAsync(Guid parkingLotId, CancellationToken ct = default) =>
        await _context.AttendancePeriodLocks
            .Where(x => x.ParkingLotId == parkingLotId)
            .OrderByDescending(x => x.FromDate)
            .ToListAsync(ct);

    /// <inheritdoc />
    public Task<bool> IsLockedAsync(Guid parkingLotId, DateOnly workDate, CancellationToken ct = default) =>
        _context.AttendancePeriodLocks.AnyAsync(
            x => x.ParkingLotId == parkingLotId && x.FromDate <= workDate && workDate <= x.ToDate,
            ct);

    /// <inheritdoc />
    public Task<AttendancePeriodLock?> GetOverlappingAsync(
        Guid parkingLotId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default) =>
        _context.AttendancePeriodLocks.FirstOrDefaultAsync(
            x => x.ParkingLotId == parkingLotId && x.FromDate <= to && from <= x.ToDate,
            ct);

    /// <inheritdoc />
    public async Task AddAsync(AttendancePeriodLock periodLock, CancellationToken ct = default)
    {
        await _context.AttendancePeriodLocks.AddAsync(periodLock, ct);
    }
}
