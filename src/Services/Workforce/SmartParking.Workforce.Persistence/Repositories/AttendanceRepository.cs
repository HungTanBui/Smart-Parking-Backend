using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

public class AttendanceRepository : IAttendanceRepository
{
    private readonly WorkforceDbContext _context;

    /// <summary>Initializes an attendance repository.</summary>
    /// <param name="context">The parking database context.</param>
    public AttendanceRepository(WorkforceDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public Task<Attendance?> GetByAssignmentIdAsync(Guid shiftAssignmentId, CancellationToken ct = default) =>
        _context.Attendances.FirstOrDefaultAsync(x => x.ShiftAssignmentId == shiftAssignmentId, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Attendance>> GetByAssignmentIdsAsync(IReadOnlyCollection<Guid> shiftAssignmentIds, CancellationToken ct = default)
    {
        if (shiftAssignmentIds.Count == 0)
        {
            return [];
        }

        return await _context.Attendances
            .Where(x => shiftAssignmentIds.Contains(x.ShiftAssignmentId))
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task AddAsync(Attendance attendance, CancellationToken ct = default)
    {
        await _context.Attendances.AddAsync(attendance, ct);
    }
}
