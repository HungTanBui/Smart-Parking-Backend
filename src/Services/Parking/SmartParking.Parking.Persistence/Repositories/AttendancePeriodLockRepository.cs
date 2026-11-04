using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Persistence.Repositories;

public class AttendancePeriodLockRepository : IAttendancePeriodLockRepository
{
    private readonly ParkingDbContext _context;

    /// <summary>Initializes an attendance period lock repository.</summary>
    /// <param name="context">The parking database context.</param>
    public AttendancePeriodLockRepository(ParkingDbContext context)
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
