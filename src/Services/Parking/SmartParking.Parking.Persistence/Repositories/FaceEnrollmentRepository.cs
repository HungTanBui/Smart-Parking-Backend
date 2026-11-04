using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Persistence.Repositories;

public class FaceEnrollmentRepository : IFaceEnrollmentRepository
{
    private readonly ParkingDbContext _context;

    /// <summary>Initializes a face enrollment repository.</summary>
    /// <param name="context">The parking database context.</param>
    public FaceEnrollmentRepository(ParkingDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public Task<FaceEnrollment?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        _context.FaceEnrollments.FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <inheritdoc />
    public Task<FaceEnrollment?> GetLatestByStaffAsync(Guid staffUserId, CancellationToken ct = default) =>
        _context.FaceEnrollments
            .Where(x => x.StaffUserId == staffUserId)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);

    /// <inheritdoc />
    public Task<FaceEnrollment?> GetLatestApprovedByStaffAsync(Guid staffUserId, CancellationToken ct = default) =>
        _context.FaceEnrollments
            .Where(x => x.StaffUserId == staffUserId && x.Status == FaceEnrollmentStatus.Approved)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);

    /// <inheritdoc />
    public Task<FaceEnrollment?> GetPendingByStaffAsync(Guid staffUserId, CancellationToken ct = default) =>
        _context.FaceEnrollments
            .Where(x => x.StaffUserId == staffUserId && x.Status == FaceEnrollmentStatus.PendingApproval)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FaceEnrollment>> GetByStaffIdsAndStatusAsync(
        IReadOnlyCollection<Guid> staffUserIds,
        FaceEnrollmentStatus status,
        CancellationToken ct = default)
    {
        if (staffUserIds.Count == 0)
        {
            return [];
        }

        return await _context.FaceEnrollments
            .Where(x => staffUserIds.Contains(x.StaffUserId) && x.Status == status)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FaceEnrollment>> GetByLotStaffAndStatusAsync(
        Guid parkingLotId,
        FaceEnrollmentStatus status,
        CancellationToken ct = default) =>
        await _context.FaceEnrollments
            .Where(enrollment => enrollment.Status == status &&
                _context.StaffAssignments.Any(assignment =>
                    assignment.ParkingLotId == parkingLotId &&
                    assignment.IsActive &&
                    assignment.StaffUserId == enrollment.StaffUserId))
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FaceEnrollment>> GetActiveByStaffAsync(Guid staffUserId, CancellationToken ct = default) =>
        await _context.FaceEnrollments
            .Where(x => x.StaffUserId == staffUserId &&
                (x.Status == FaceEnrollmentStatus.Approved || x.Status == FaceEnrollmentStatus.PendingApproval))
            .ToListAsync(ct);

    /// <inheritdoc />
    public async Task AddAsync(FaceEnrollment enrollment, CancellationToken ct = default)
    {
        await _context.FaceEnrollments.AddAsync(enrollment, ct);
    }
}
