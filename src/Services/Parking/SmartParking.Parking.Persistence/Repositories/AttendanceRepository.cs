using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Persistence.Repositories;

public class AttendanceRepository : IAttendanceRepository
{
    private readonly ParkingDbContext _context;

    /// <summary>Initializes an attendance repository.</summary>
    /// <param name="context">The parking database context.</param>
    public AttendanceRepository(ParkingDbContext context)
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
