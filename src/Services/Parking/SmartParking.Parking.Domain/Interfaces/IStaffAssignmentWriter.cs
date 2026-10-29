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
}
