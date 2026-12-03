using SmartParking.Workforce.Application.Interfaces;

namespace SmartParking.Workforce.Application.Common.Security;

/// <summary>
/// Lot-level access rules for Workforce, answered from the Parking service through <see cref="IParkingLotGateway"/>.
/// </summary>
public class LotAccess
{
    private readonly IParkingLotGateway _lots;

    /// <summary>
    /// Creates the access checker.
    /// </summary>
    /// <param name="lots">Gateway to the Parking service.</param>
    public LotAccess(IParkingLotGateway lots)
    {
        _lots = lots;
    }

    /// <summary>
    /// Whether the manager owns the lot.
    /// </summary>
    /// <param name="lotId">The lot id.</param>
    /// <param name="managerId">The manager user id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the lot exists and is assigned to this manager.</returns>
    public virtual async Task<bool> IsManagedByAsync(Guid lotId, Guid managerId, CancellationToken cancellationToken)
    {
        var lot = await _lots.GetSummaryAsync(lotId, cancellationToken);
        return lot?.ManagerId is { } owner && owner == managerId;
    }

    /// <summary>
    /// Whether a staff member is currently on duty at the lot (an unassigned person cannot clock in or out there).
    /// </summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="lotId">The lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the person's active assignment is at this lot.</returns>
    public virtual async Task<bool> IsOnDutyAsync(Guid staffUserId, Guid lotId, CancellationToken cancellationToken)
    {
        var active = await _lots.GetActiveByStaffIdAsync(staffUserId, cancellationToken);
        return active?.ParkingLotId == lotId;
    }
}
