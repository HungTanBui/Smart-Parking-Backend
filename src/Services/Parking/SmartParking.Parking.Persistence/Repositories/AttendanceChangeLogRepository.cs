using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Persistence.Repositories;

public class AttendanceChangeLogRepository : IAttendanceChangeLogRepository
{
    private readonly ParkingDbContext _context;

    /// <summary>Initializes an attendance change log repository.</summary>
    /// <param name="context">The parking database context.</param>
    public AttendanceChangeLogRepository(ParkingDbContext context)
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
