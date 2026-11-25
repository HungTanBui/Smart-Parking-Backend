using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Domain.Interfaces;

public interface IAttendancePeriodLockRepository
{
    /// <summary>Gets all attendance locks for a parking lot.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The lot locks ordered by date.</returns>
    Task<IReadOnlyList<AttendancePeriodLock>> GetByLotAsync(Guid parkingLotId, CancellationToken ct = default);

    /// <summary>Determines whether a lot work date is locked.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="workDate">The work date.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True when any lock covers the work date.</returns>
    Task<bool> IsLockedAsync(Guid parkingLotId, DateOnly workDate, CancellationToken ct = default);

    /// <summary>Gets an existing lock that overlaps an inclusive date range.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="from">The first requested date.</param>
    /// <param name="to">The last requested date.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>An overlapping lock when found; otherwise null.</returns>
    Task<AttendancePeriodLock?> GetOverlappingAsync(Guid parkingLotId, DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Adds a period lock to the current unit of work.</summary>
    /// <param name="periodLock">The lock to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddAsync(AttendancePeriodLock periodLock, CancellationToken ct = default);
}
