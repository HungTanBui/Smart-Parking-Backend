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
}
