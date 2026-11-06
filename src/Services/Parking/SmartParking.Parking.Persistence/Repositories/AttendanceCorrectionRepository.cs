using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Persistence.Repositories;

public class AttendanceCorrectionRepository : IAttendanceCorrectionRepository
{
    private readonly ParkingDbContext _context;

    /// <summary>Initializes an attendance correction repository.</summary>
    /// <param name="context">The parking database context.</param>
    public AttendanceCorrectionRepository(ParkingDbContext context)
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
