namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Read-only lookups against Parking Service that decide who may act on a lot.
/// </summary>
public interface IParkingLotGateway
{
    /// <summary>
    /// Gets the manager of a lot, or null when the lot has none or Parking cannot be reached (fail closed).
    /// </summary>
    /// <param name="parkingLotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Guid?> GetLotManagerIdAsync(Guid parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns true when the staff member has an active assignment at the lot; false when Parking cannot be reached (fail closed).
    /// </summary>
    /// <param name="staffUserId">Staff user id.</param>
    /// <param name="parkingLotId">Lot id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<bool> IsStaffOnDutyAsync(Guid staffUserId, Guid parkingLotId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Notifies Parking Service best-effort that a lot's revenue or payments changed so live dashboards refresh.
    /// </summary>
    /// <param name="parkingLotId">Affected parking lot identifier.</param>
    /// <param name="reason">Short category describing the mutation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous notification.</returns>
    Task NotifyLotRevenueChangedAsync(Guid parkingLotId, string reason, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
