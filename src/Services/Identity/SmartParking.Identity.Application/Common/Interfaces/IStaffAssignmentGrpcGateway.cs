namespace SmartParking.Identity.Application.Common.Interfaces;

/// <summary>
/// One active staff-to-lot assignment as reported by the Parking service.
/// </summary>
/// <param name="AssignmentId">Assignment identifier.</param>
/// <param name="StaffUserId">Assigned staff user.</param>
/// <param name="ParkingLotId">Lot the staff works at.</param>
/// <param name="LotName">Lot display name.</param>
/// <param name="LotCode">Lot code.</param>
/// <param name="AssignedFrom">Start of the assignment (UTC).</param>
/// <param name="LotManagerUserId">Manager of the lot, or null when the lot has no manager.</param>
public record StaffAssignmentSummary(
    Guid AssignmentId,
    Guid StaffUserId,
    Guid ParkingLotId,
    string LotName,
    string LotCode,
    DateTimeOffset AssignedFrom,
    Guid? LotManagerUserId = null
);

public interface IStaffAssignmentGrpcGateway
{
    Task<IReadOnlyDictionary<Guid, StaffAssignmentSummary>> GetActiveAssignmentsAsync(
        IEnumerable<Guid>? staffUserIds = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets every active assignment of one staff member for an authorization decision.
    /// Unlike <see cref="GetActiveAssignmentsAsync"/>, a failed lookup throws instead of returning an empty result.
    /// </summary>
    /// <param name="staffUserId">The staff user to look up.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>All active assignments of the staff member; empty when none.</returns>
    /// <exception cref="Exceptions.ServiceUnavailableException">The Parking service could not be reached.</exception>
    Task<IReadOnlyList<StaffAssignmentSummary>> GetActiveAssignmentsForStaffAsync(
        Guid staffUserId,
        CancellationToken cancellationToken = default);
}
