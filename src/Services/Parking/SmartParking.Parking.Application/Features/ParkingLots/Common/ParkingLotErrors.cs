using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Models.Exceptions;

namespace SmartParking.Parking.Application.Features.ParkingLots.Common;

/// <summary>Shared factory helpers for parking lot domain/application errors.</summary>
public static class ParkingLotErrors
{
    /// <summary>404 "Không tìm thấy bãi đỗ." (also used for deactivated lots seen by non-admins).</summary>
    /// <returns>The constructed <see cref="NotFoundException"/>.</returns>
    public static NotFoundException NotFound() =>
        new(ErrorCodes.CODE_NOT_FOUND, "id", ErrorCodes.MSG_LOT_NOT_FOUND);
}
