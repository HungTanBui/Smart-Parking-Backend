using SmartParking.Workforce.Domain.Entities;
using SmartParking.Workforce.Domain.Enums;

namespace SmartParking.Workforce.Domain.Interfaces;

public interface IAttendanceCorrectionRepository
{
    /// <summary>Gets a correction by identifier.</summary>
    /// <param name="id">The correction identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The correction when found; otherwise null.</returns>
    Task<AttendanceCorrection?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Gets the pending correction for an assignment.</summary>
    /// <param name="shiftAssignmentId">The assignment identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The pending correction when found; otherwise null.</returns>
    Task<AttendanceCorrection?> GetPendingByAssignmentAsync(Guid shiftAssignmentId, CancellationToken ct = default);

    /// <summary>Checks whether any attendance correction exists for the specified assignment.</summary>
    /// <param name="shiftAssignmentId">The assignment identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>True when at least one correction references the assignment; otherwise false.</returns>
    Task<bool> ExistsForAssignmentAsync(Guid shiftAssignmentId, CancellationToken ct = default);

    /// <summary>Gets corrections for a lot and status.</summary>
    /// <param name="parkingLotId">The parking lot identifier.</param>
    /// <param name="status">The correction status.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching corrections.</returns>
    Task<IReadOnlyList<AttendanceCorrection>> GetByLotAndStatusAsync(Guid parkingLotId, CorrectionStatus status, CancellationToken ct = default);

    /// <summary>Adds a correction to the current unit of work.</summary>
    /// <param name="correction">The correction to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddAsync(AttendanceCorrection correction, CancellationToken ct = default);
}
