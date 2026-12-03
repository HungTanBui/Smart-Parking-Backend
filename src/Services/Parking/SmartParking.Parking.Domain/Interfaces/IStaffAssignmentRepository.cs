using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Domain.Interfaces;

public interface IStaffAssignmentRepository
{
    /// <summary>
    /// Gets the primary active staff assignment for a given staff user ID.
    /// </summary>
    /// <param name="staffUserId">The unique identifier of the staff user.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>The active <see cref="StaffAssignment"/> if found, otherwise null.</returns>
    Task<StaffAssignment?> GetActiveByStaffIdAsync(Guid staffUserId, CancellationToken ct = default);

    /// <summary>
    /// Gets all active assignments for a given staff user ID.
    /// </summary>
    /// <param name="staffUserId">The unique identifier of the staff user.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of active staff assignments.</returns>
    Task<IReadOnlyList<StaffAssignment>> GetActiveAssignmentsByStaffIdAsync(Guid staffUserId, CancellationToken ct = default);

    /// <summary>
    /// Gets all active staff assignments currently operating at a specified parking lot.
    /// </summary>
    /// <param name="parkingLotId">The unique identifier of the parking lot.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of active staff assignments at the lot.</returns>
    Task<IReadOnlyList<StaffAssignment>> GetActiveAssignmentsByLotIdAsync(Guid parkingLotId, CancellationToken ct = default);

    /// <summary>
    /// Retrieves filtered staff assignments based on optional parking lot ID, staff user ID, and active status.
    /// </summary>
    /// <param name="parkingLotId">Optional parking lot filter.</param>
    /// <param name="staffUserId">Optional staff user filter.</param>
    /// <param name="activeOnly">Optional filter to retrieve only currently active assignments.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A read-only list of matching staff assignments.</returns>
    Task<IReadOnlyList<StaffAssignment>> GetAllAssignmentsAsync(Guid? parkingLotId = null, Guid? staffUserId = null, bool? activeOnly = null, CancellationToken ct = default);

    /// <summary>
    /// Gets a staff assignment by its unique ID.
    /// </summary>
    /// <param name="id">The assignment ID.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>The staff assignment if found, otherwise null.</returns>
    Task<StaffAssignment?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Adds a new staff assignment entity to the persistence store.
    /// </summary>
    /// <param name="assignment">The staff assignment to add.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task AddAsync(StaffAssignment assignment, CancellationToken ct = default);

    /// <summary>
    /// Updates an existing staff assignment entity in the persistence store.
    /// </summary>
    /// <param name="assignment">The staff assignment to update.</param>
    /// <param name="ct">Cancellation token for the asynchronous operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task UpdateAsync(StaffAssignment assignment, CancellationToken ct = default);
}
