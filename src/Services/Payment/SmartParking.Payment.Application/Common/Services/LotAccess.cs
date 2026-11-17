using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;

namespace SmartParking.Payment.Application.Common.Services;

/// <summary>
/// Decides who may handle cash at a lot: an admin, the lot's manager, or staff on duty there.
/// </summary>
public static class LotAccess
{
    /// <summary>
    /// Throws <see cref="ForbiddenException"/> unless the caller may act at the lot. A null lot (legacy row) is admin-only.
    /// </summary>
    /// <param name="parkingLots">Parking lot gateway.</param>
    /// <param name="lotId">Lot to act at.</param>
    /// <param name="userId">Caller id.</param>
    /// <param name="isAdmin">Caller has the Admin role.</param>
    /// <param name="isManager">Caller has the Manager role.</param>
    /// <param name="isStaff">Caller has the Staff role.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public static async Task EnsureCanActAtLotAsync(
        IParkingLotGateway parkingLots,
        Guid? lotId,
        Guid userId,
        bool isAdmin,
        bool isManager,
        bool isStaff,
        CancellationToken cancellationToken)
    {
        var allowed = isAdmin
            || (lotId is Guid lot
                && ((isManager && await parkingLots.GetLotManagerIdAsync(lot, cancellationToken) == userId)
                    || (isStaff && await parkingLots.IsStaffOnDutyAsync(userId, lot, cancellationToken))));

        if (!allowed)
        {
            throw new ForbiddenException(PaymentMessages.CashLotForbidden, ErrorCodes.CODE_CASH_LOT_FORBIDDEN);
        }
    }
}
