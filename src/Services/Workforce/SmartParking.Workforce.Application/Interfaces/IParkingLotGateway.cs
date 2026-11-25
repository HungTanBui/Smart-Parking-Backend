namespace SmartParking.Workforce.Application.Interfaces;

/// <summary>
/// The parking lot data Workforce needs from the Parking service (read over gRPC).
/// </summary>
/// <param name="Id">The lot id.</param>
/// <param name="Code">The lot code, e.g. "lot-outdoor".</param>
/// <param name="Name">The lot name.</param>
/// <param name="IsActive">Whether the lot is open for use.</param>
/// <param name="ManagerId">The manager who owns the lot; null when it has none.</param>
/// <param name="Latitude">Lot latitude.</param>
/// <param name="Longitude">Lot longitude.</param>
/// <param name="EntranceLatitude">Entrance latitude when set; preferred for the attendance location check.</param>
/// <param name="EntranceLongitude">Entrance longitude when set.</param>
public sealed record LotInfo(
    Guid Id,
    string Code,
    string Name,
    bool IsActive,
    Guid? ManagerId,
    decimal Latitude,
    decimal Longitude,
    decimal? EntranceLatitude,
    decimal? EntranceLongitude);

/// <summary>
/// An active "staff works at this lot" assignment kept by the Parking service.
/// </summary>
/// <param name="AssignmentId">The assignment id in Parking.</param>
/// <param name="StaffUserId">The staff member.</param>
/// <param name="ParkingLotId">The lot.</param>
/// <param name="AssignedFrom">When the assignment started.</param>
public sealed record LotStaffAssignment(Guid AssignmentId, Guid StaffUserId, Guid ParkingLotId, DateTimeOffset AssignedFrom);

/// <summary>
/// Reads lots and lot staff assignments from the Parking service. Throws
/// <see cref="Common.Exceptions.ServiceUnavailableException"/> when Parking cannot be reached.
/// </summary>
public interface IParkingLotGateway
{
    /// <summary>
    /// Gets a lot by id.
    /// </summary>
    /// <param name="lotId">The lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The lot, or null when it does not exist.</returns>
    Task<LotInfo?> GetSummaryAsync(Guid lotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the staff currently on duty at a lot.
    /// </summary>
    /// <param name="lotId">The lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The active assignments of the lot (empty for an unknown lot).</returns>
    Task<IReadOnlyList<LotStaffAssignment>> GetActiveAssignmentsByLotIdAsync(Guid lotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the lot a staff member currently works at.
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The active assignment, or null when the person is not on duty anywhere.</returns>
    Task<LotStaffAssignment?> GetActiveByStaffIdAsync(Guid staffUserId, CancellationToken cancellationToken = default);
}
