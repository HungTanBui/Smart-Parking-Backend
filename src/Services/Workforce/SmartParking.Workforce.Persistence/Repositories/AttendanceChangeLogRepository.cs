using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

public class AttendanceChangeLogRepository : IAttendanceChangeLogRepository
{
    private readonly WorkforceDbContext _context;

    /// <summary>Initializes an attendance change log repository.</summary>
    /// <param name="context">The parking database context.</param>
    public AttendanceChangeLogRepository(WorkforceDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AttendanceChangeLog>> GetByAssignmentAsync(Guid shiftAssignmentId, CancellationToken ct = default) =>
        await _context.AttendanceChangeLogs
            .Where(x => x.ShiftAssignmentId == shiftAssignmentId)
            .OrderByDescending(x => x.ChangedAt)
            .ToListAsync(ct);

    /// <inheritdoc />
    public async Task AddAsync(AttendanceChangeLog changeLog, CancellationToken ct = default)
    {
        await _context.AttendanceChangeLogs.AddAsync(changeLog, ct);
    }
}
