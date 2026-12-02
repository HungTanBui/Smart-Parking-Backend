using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

public class AttendanceCorrectionRepository : IAttendanceCorrectionRepository
{
    private readonly WorkforceDbContext _context;

    /// <summary>Initializes an attendance correction repository.</summary>
    /// <param name="context">The parking database context.</param>
    public AttendanceCorrectionRepository(WorkforceDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public Task<AttendanceCorrection?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _context.AttendanceCorrections.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public Task<AttendanceCorrection?> GetPendingByAssignmentAsync(Guid shiftAssignmentId, CancellationToken ct = default) =>
        _context.AttendanceCorrections.FirstOrDefaultAsync(
            x => x.ShiftAssignmentId == shiftAssignmentId && x.Status == CorrectionStatus.Pending,
            ct);

    /// <inheritdoc />
    public Task<bool> ExistsForAssignmentAsync(Guid shiftAssignmentId, CancellationToken ct = default) =>
        _context.AttendanceCorrections.AsNoTracking().AnyAsync(x => x.ShiftAssignmentId == shiftAssignmentId, ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<AttendanceCorrection>> GetByLotAndStatusAsync(
        Guid parkingLotId,
        CorrectionStatus status,
        CancellationToken ct = default) =>
        await _context.AttendanceCorrections
            .Include(x => x.ShiftAssignment)
            .ThenInclude(x => x.Shift)
            .Where(x => x.ParkingLotId == parkingLotId && x.Status == status)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(ct);

    /// <inheritdoc />
    public async Task AddAsync(AttendanceCorrection correction, CancellationToken ct = default)
    {
        await _context.AttendanceCorrections.AddAsync(correction, ct);
    }
}
