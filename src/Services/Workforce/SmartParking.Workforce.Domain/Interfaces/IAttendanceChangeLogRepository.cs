using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Domain.Interfaces;

public interface IAttendanceChangeLogRepository
{
    /// <summary>Gets change history for an assignment.</summary>
    /// <param name="shiftAssignmentId">The assignment identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The ordered change history.</returns>
    Task<IReadOnlyList<AttendanceChangeLog>> GetByAssignmentAsync(Guid shiftAssignmentId, CancellationToken ct = default);

    /// <summary>Adds a change log to the current unit of work.</summary>
    /// <param name="changeLog">The change log to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddAsync(AttendanceChangeLog changeLog, CancellationToken ct = default);
}
