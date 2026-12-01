using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

public class ShiftAssignmentRepository : IShiftAssignmentRepository
{
    private readonly WorkforceDbContext _context;

    /// <summary>Initializes a shift assignment repository.</summary>
    /// <param name="context">The parking database context.</param>
    public ShiftAssignmentRepository(WorkforceDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public Task<ShiftAssignment?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _context.ShiftAssignments.Include(x => x.Shift).FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShiftAssignment>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken ct = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await _context.ShiftAssignments
            .Include(x => x.Shift)
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShiftAssignment>> GetByLotAndDateRangeAsync(
        Guid parkingLotId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default) =>
        await _context.ShiftAssignments
            .Include(x => x.Shift)
            .Where(x => x.ParkingLotId == parkingLotId && x.WorkDate >= from && x.WorkDate <= to)
            .OrderBy(x => x.StartsAt)
            .ToListAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShiftAssignment>> GetByStaffAndTimeRangeAsync(
        Guid staffUserId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        CancellationToken ct = default) =>
        await _context.ShiftAssignments
            .Include(x => x.Shift)
            .Where(x => x.StaffUserId == staffUserId && x.StartsAt < endsAt && startsAt < x.EndsAt)
            .OrderBy(x => x.StartsAt)
            .ToListAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShiftAssignment>> GetByStaffAndDateRangeAsync(
        Guid staffUserId,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default) =>
        await _context.ShiftAssignments
            .Include(x => x.Shift)
            .Where(x => x.StaffUserId == staffUserId && x.WorkDate >= from && x.WorkDate <= to)
            .OrderBy(x => x.StartsAt)
            .ToListAsync(ct);

    /// <summary>
    /// Gets all shift assignments for a staff member at a specific parking lot, ordered by start time descending.
    /// </summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching shift assignments.</returns>
    public async Task<IReadOnlyList<ShiftAssignment>> GetByLotAndStaffAsync(
        Guid parkingLotId,
        Guid staffUserId,
        CancellationToken ct = default) =>
        await _context.ShiftAssignments
            .Include(x => x.Shift)
            .Where(x => x.ParkingLotId == parkingLotId && x.StaffUserId == staffUserId)
            .OrderByDescending(x => x.StartsAt)
            .ToListAsync(ct);

    /// <inheritdoc />
    public async Task AddAsync(ShiftAssignment assignment, CancellationToken ct = default)
    {
        await _context.ShiftAssignments.AddAsync(assignment, ct);
    }

    /// <inheritdoc />
    public async Task AddRangeAsync(IReadOnlyCollection<ShiftAssignment> assignments, CancellationToken ct = default)
    {
        await _context.ShiftAssignments.AddRangeAsync(assignments, ct);
    }

    /// <inheritdoc />
    public void Remove(ShiftAssignment assignment)
    {
        _context.ShiftAssignments.Remove(assignment);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShiftAssignment>> GetStartedInWindowAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken ct = default) =>
        await _context.ShiftAssignments
            .Include(x => x.Shift)
            .Where(x => x.StartsAt > from && x.StartsAt <= to)
            .OrderBy(x => x.StartsAt)
            .ToListAsync(ct);
}
