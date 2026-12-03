using SmartParking.Workforce.Domain.Entities;

namespace SmartParking.Workforce.Domain.Interfaces;

public interface IAttendanceRepository
{
    /// <summary>Gets attendance for one assignment.</summary>
    /// <param name="shiftAssignmentId">The assignment identifier.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The attendance when found; otherwise null.</returns>
    Task<Attendance?> GetByAssignmentIdAsync(Guid shiftAssignmentId, CancellationToken ct = default);

    /// <summary>Gets attendance rows for multiple assignments.</summary>
    /// <param name="shiftAssignmentIds">The assignment identifiers.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching attendance rows.</returns>
    Task<IReadOnlyList<Attendance>> GetByAssignmentIdsAsync(IReadOnlyCollection<Guid> shiftAssignmentIds, CancellationToken ct = default);

    /// <summary>Adds attendance to the current unit of work.</summary>
    /// <param name="attendance">The attendance to add.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task representing the operation.</returns>
    Task AddAsync(Attendance attendance, CancellationToken ct = default);
}
