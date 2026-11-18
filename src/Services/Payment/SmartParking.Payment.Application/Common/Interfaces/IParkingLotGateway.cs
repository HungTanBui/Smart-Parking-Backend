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
}
