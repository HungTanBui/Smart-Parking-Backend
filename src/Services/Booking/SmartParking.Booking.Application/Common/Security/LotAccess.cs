using SmartParking.Booking.Application.Interfaces;

namespace SmartParking.Booking.Application.Common.Security;

/// <summary>
/// The signed-in caller as the per-lot checks need it. Roles come from the access token; a token can carry more
/// than one role, so each flag is read separately.
/// </summary>
/// <param name="UserId">Identity user id of the caller.</param>
/// <param name="IsAdmin">The caller has the Admin role (may act on every lot).</param>
/// <param name="IsManager">The caller has the Manager role (may act on the lots assigned to them).</param>
/// <param name="IsStaff">The caller has the Staff role (may read bookings of the lot they are on duty at).</param>
public sealed record LotCaller(Guid UserId, bool IsAdmin, bool IsManager, bool IsStaff);

/// <summary>
/// Same rule as Parking's LotAccess, asked over gRPC because Booking does not own lots or staff assignments:
/// Admin always; a Manager only on lots whose manager is them; a Staff member only at the lot of their active assignment.
/// </summary>
public class LotAccess
{
    private readonly IParkingSlotGateway _parking;

    /// <summary>Creates the checker over the Parking gateway.</summary>
    /// <param name="parking">Parking service gateway (lot manager and staff assignment lookups).</param>
    public LotAccess(IParkingSlotGateway parking)
    {
        _parking = parking;
    }

    /// <summary>Admin, or the Manager the lot is assigned to.</summary>
    /// <param name="caller">The signed-in caller.</param>
    /// <param name="lotId">The lot acted on.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the caller may manage the lot.</returns>
    public async Task<bool> CanManageAsync(LotCaller caller, Guid lotId, CancellationToken cancellationToken)
    {
        if (caller.IsAdmin)
        {
            return true;
        }

        return caller.IsManager && await _parking.GetLotManagerIdAsync(lotId, cancellationToken) == caller.UserId;
    }

    /// <summary>Anyone who may manage the lot, or a Staff member currently on duty there.</summary>
    /// <param name="caller">The signed-in caller.</param>
    /// <param name="lotId">The lot acted on.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the caller may see the lot's day-to-day data.</returns>
    public async Task<bool> CanOperateAsync(LotCaller caller, Guid lotId, CancellationToken cancellationToken)
    {
        if (await CanManageAsync(caller, lotId, cancellationToken))
        {
            return true;
        }

        return caller.IsStaff && await _parking.IsStaffOnDutyAsync(caller.UserId, lotId, cancellationToken);
    }
}
