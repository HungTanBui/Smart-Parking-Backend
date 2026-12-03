using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Domain.Interfaces;

public interface IShiftAssignmentRepository
{
    /// <summary>Gets an assignment by identifier, including its shift.</summary>
    /// <param name="id">The assignment identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The assignment when found; otherwise null.</returns>
    Task<ShiftAssignment?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Gets assignments by identifiers, including their shifts.</summary>
    /// <param name="ids">The assignment identifiers.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching assignments.</returns>
    Task<IReadOnlyList<ShiftAssignment>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Gets lot assignments whose work dates fall in the inclusive range.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="from">The first work date.</param>
    /// <param name="to">The last work date.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching assignments.</returns>
    Task<IReadOnlyList<ShiftAssignment>> GetByLotAndDateRangeAsync(Guid parkingLotId, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Gets staff assignments that overlap a time range across all parking lots.</summary>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="startsAt">The requested range start.</param>
    /// <param name="endsAt">The requested range end.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The overlapping assignments.</returns>
    Task<IReadOnlyList<ShiftAssignment>> GetByStaffAndTimeRangeAsync(Guid staffUserId, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken ct = default);

    /// <summary>Gets staff assignments whose work dates fall in the inclusive range.</summary>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="from">The first work date.</param>
    /// <param name="to">The last work date.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching assignments.</returns>
    Task<IReadOnlyList<ShiftAssignment>> GetByStaffAndDateRangeAsync(Guid staffUserId, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Gets all shift assignments for a staff member at a specific parking lot, newest first.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="staffUserId">The staff user identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching shift assignments ordered by start time descending.</returns>
    Task<IReadOnlyList<ShiftAssignment>> GetByLotAndStaffAsync(Guid parkingLotId, Guid staffUserId, CancellationToken ct = default);

    /// <summary>Adds an assignment to the current unit of work.</summary>
    /// <param name="assignment">The assignment to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddAsync(ShiftAssignment assignment, CancellationToken ct = default);

    /// <summary>Adds assignments to the current unit of work.</summary>
    /// <param name="assignments">The assignments to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddRangeAsync(IReadOnlyCollection<ShiftAssignment> assignments, CancellationToken ct = default);

    /// <summary>Removes an assignment from the current unit of work.</summary>
    /// <param name="assignment">The assignment to remove.</param>
    void Remove(ShiftAssignment assignment);

    /// <summary>Gets assignments across all lots whose start timestamp falls in <c>(from, to]</c>, including their shifts.</summary>
    /// <param name="from">The exclusive start of the window.</param>
    /// <param name="to">The inclusive end of the window.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching assignments ordered by start time.</returns>
    Task<IReadOnlyList<ShiftAssignment>> GetStartedInWindowAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct = default);
}
