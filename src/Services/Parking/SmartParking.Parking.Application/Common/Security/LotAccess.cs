using SmartParking.Parking.Domain.Interfaces;

namespace SmartParking.Parking.Application.Common.Security;

/// <summary>
/// The signed-in caller as the per-lot checks need it. Roles come from the access token; a token can carry more
/// than one role, so each flag is read separately.
/// </summary>
/// <param name="UserId">Identity user id of the caller.</param>
/// <param name="IsAdmin">The caller has the Admin role (may act on every lot).</param>
/// <param name="IsManager">The caller has the Manager role (may act on the lots assigned to them).</param>
/// <param name="IsStaff">The caller has the Staff role (may operate the lot they are on duty at).</param>
public sealed record LotCaller(Guid UserId, bool IsAdmin, bool IsManager, bool IsStaff);

/// <summary>
/// One place for "may this caller act on this lot": Admin always; a Manager only on lots whose
/// <c>ManagerId</c> is them; a Staff member only (for day-to-day operations) at the lot of their active assignment.
/// </summary>
public class LotAccess
{
    private readonly IParkingLotRepository _lots;
    private readonly IStaffAssignmentRepository _assignments;

    /// <summary>Creates the checker over the lot and staff assignment repositories.</summary>
    /// <param name="lots">Parking lots (owner lookup).</param>
    /// <param name="assignments">Staff assignments (on-duty lookup).</param>
    public LotAccess(IParkingLotRepository lots, IStaffAssignmentRepository assignments)
    {
        _lots = lots;
        _assignments = assignments;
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

        return caller.IsManager && await _lots.IsManagedByAsync(lotId, caller.UserId, cancellationToken);
    }

    /// <summary>Anyone who may manage the lot, or a Staff member currently on duty there.</summary>
    /// <param name="caller">The signed-in caller.</param>
    /// <param name="lotId">The lot acted on.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the caller may run day-to-day operations at the lot.</returns>
    public async Task<bool> CanOperateAsync(LotCaller caller, Guid lotId, CancellationToken cancellationToken)
    {
        if (await CanManageAsync(caller, lotId, cancellationToken))
        {
            return true;
        }

        return caller.IsStaff && await IsOnDutyAsync(caller.UserId, lotId, cancellationToken);
    }

    /// <summary>The staff member has an active assignment at the lot.</summary>
    /// <param name="staffUserId">The staff member.</param>
    /// <param name="lotId">The lot.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the staff member is on duty at the lot.</returns>
    public async Task<bool> IsOnDutyAsync(Guid staffUserId, Guid lotId, CancellationToken cancellationToken)
    {
        var active = await _assignments.GetActiveAssignmentsByStaffIdAsync(staffUserId, cancellationToken);
        return active.Any(a => a.ParkingLotId == lotId);
    }
}
