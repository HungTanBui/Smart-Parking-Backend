using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Infrastructure.Persistence.Context;

namespace SmartParking.Parking.Persistence.Repositories;

public class StaffAssignmentRepository : IStaffAssignmentRepository
{
    private readonly ParkingDbContext _context;

    public StaffAssignmentRepository(ParkingDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Retrieves the most recent active staff assignment for a staff member including the associated lot details.
    /// </summary>
    /// <param name="staffUserId">The staff user ID.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active staff assignment, or null if unassigned.</returns>
    public async Task<StaffAssignment?> GetActiveByStaffIdAsync(Guid staffUserId, CancellationToken ct = default)
    {
        return await _context.StaffAssignments
            .Include(x => x.ParkingLot)
            .Where(x => x.StaffUserId == staffUserId && x.IsActive)
            .OrderByDescending(x => x.AssignedFrom)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// Retrieves all active staff assignments for a staff member.
    /// </summary>
    /// <param name="staffUserId">The staff user ID.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of active assignments for the staff user.</returns>
    public async Task<IReadOnlyList<StaffAssignment>> GetActiveAssignmentsByStaffIdAsync(Guid staffUserId, CancellationToken ct = default)
    {
        return await _context.StaffAssignments
            .Include(x => x.ParkingLot)
            .Where(x => x.StaffUserId == staffUserId && x.IsActive)
            .OrderByDescending(x => x.AssignedFrom)
            .ToListAsync(ct);
    }

    /// <summary>
    /// Retrieves all active staff members assigned to a specific parking lot.
    /// </summary>
    /// <param name="parkingLotId">The parking lot ID.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of active staff assignments at the specified lot.</returns>
    public async Task<IReadOnlyList<StaffAssignment>> GetActiveAssignmentsByLotIdAsync(Guid parkingLotId, CancellationToken ct = default)
    {
        return await _context.StaffAssignments
            .Include(x => x.ParkingLot)
            .Where(x => x.ParkingLotId == parkingLotId && x.IsActive)
            .OrderByDescending(x => x.AssignedFrom)
            .ToListAsync(ct);
    }

    /// <summary>
    /// Queries staff assignments with optional filtering by parking lot ID, staff user ID, and active status.
    /// </summary>
    /// <param name="parkingLotId">Optional parking lot filter.</param>
    /// <param name="staffUserId">Optional staff user filter.</param>
    /// <param name="activeOnly">Optional filter to retrieve only active assignments.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of matching staff assignments.</returns>
    public async Task<IReadOnlyList<StaffAssignment>> GetAllAssignmentsAsync(
        Guid? parkingLotId = null,
        Guid? staffUserId = null,
        bool? activeOnly = null,
        CancellationToken ct = default)
    {
        var query = _context.StaffAssignments
            .Include(x => x.ParkingLot)
            .AsQueryable();

        if (parkingLotId.HasValue && parkingLotId.Value != Guid.Empty)
        {
            query = query.Where(x => x.ParkingLotId == parkingLotId.Value);
        }

        if (staffUserId.HasValue && staffUserId.Value != Guid.Empty)
        {
            query = query.Where(x => x.StaffUserId == staffUserId.Value);
        }

        if (activeOnly.HasValue)
        {
            query = query.Where(x => x.IsActive == activeOnly.Value);
        }

        return await query
            .OrderByDescending(x => x.AssignedFrom)
            .ToListAsync(ct);
    }

    /// <summary>
    /// Retrieves a single staff assignment by its unique identifier.
    /// </summary>
    /// <param name="id">The assignment ID.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>The staff assignment entity if found, otherwise null.</returns>
    public async Task<StaffAssignment?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await _context.StaffAssignments
            .Include(x => x.ParkingLot)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    /// <summary>
    /// Asynchronously persists a new staff assignment to the database.
    /// </summary>
    /// <param name="assignment">The staff assignment entity to insert.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the asynchronous save operation.</returns>
    public async Task AddAsync(StaffAssignment assignment, CancellationToken ct = default)
    {
        await _context.StaffAssignments.AddAsync(assignment, ct);
        await _context.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Asynchronously updates an existing staff assignment in the database.
    /// </summary>
    /// <param name="assignment">The staff assignment entity to update.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the asynchronous save operation.</returns>
    public async Task UpdateAsync(StaffAssignment assignment, CancellationToken ct = default)
    {
        _context.StaffAssignments.Update(assignment);
        await _context.SaveChangesAsync(ct);
    }
}
