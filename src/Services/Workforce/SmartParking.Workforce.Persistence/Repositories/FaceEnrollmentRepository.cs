using Microsoft.EntityFrameworkCore;
using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;
using SmartParking.Workforce.Domain.Interfaces;
using SmartParking.Workforce.Persistence.Context;

namespace SmartParking.Workforce.Persistence.Repositories;

public class FaceEnrollmentRepository : IFaceEnrollmentRepository
{
    private readonly WorkforceDbContext _context;

    /// <summary>Initializes a face enrollment repository.</summary>
    /// <param name="context">The parking database context.</param>
    public FaceEnrollmentRepository(WorkforceDbContext context)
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
