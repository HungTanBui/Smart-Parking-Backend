using SmartParking.Parking.Domain.Entities;

namespace SmartParking.Parking.Domain.Interfaces;

/// <summary>
/// Writes assignments that must respect "one staff member = one lot" even when two lot owners assign the
/// same person at the same moment.
/// </summary>
public interface IStaffAssignmentWriter
{
    /// <summary>
    /// Saves <paramref name="assignment"/> only if its staff member has no active assignment at any lot.
    /// The check and the insert run in one serializable transaction. Returns false when the person is taken.
    /// </summary>
    Task<bool> TryAddIfStaffUnassignedAsync(StaffAssignment assignment, CancellationToken cancellationToken);

    /// <summary>
    /// Moves a staff member: ends exactly the active assignments in <paramref name="expectedActiveIds"/> (with
    /// <paramref name="endNote"/>) and saves <paramref name="replacement"/>, in one serializable transaction with a
    /// single save. Returns false, changing nothing, when the person's active assignments are no longer exactly the
    /// expected ones (someone changed them after the caller checked who owns them).
    /// </summary>
    Task<bool> TryTransferAsync(
        IReadOnlyCollection<Guid> expectedActiveIds,
        StaffAssignment replacement,
        string endNote,
        CancellationToken cancellationToken);
}
