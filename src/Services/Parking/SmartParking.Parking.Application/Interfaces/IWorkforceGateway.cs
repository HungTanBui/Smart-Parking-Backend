namespace SmartParking.Parking.Application.Interfaces;

/// <summary>
/// Calls into the Workforce service (shifts and attendance live there).
/// </summary>
public interface IWorkforceGateway
{
    /// <summary>
    /// Removes a staff member's shifts at a lot that have not started yet (they were just taken off the lot).
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of shifts removed.</returns>
    Task<int> ReleaseStaffFromLotAsync(Guid staffUserId, Guid lotId, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the staff member is on shift at the lot now (row 18).
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Whether the staff member may act at the lot now.</returns>
    Task<bool> IsStaffOnShiftAsync(Guid staffUserId, Guid lotId, CancellationToken cancellationToken);
}
