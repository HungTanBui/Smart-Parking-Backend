using SmartParking.Shared.Contracts.Errors;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.Common.Models.Exceptions;

namespace SmartParking.Parking.Application.Features.ParkingLots.Common;

public static class ParkingLotErrors
{
    /// <summary>404 "Không tìm thấy bãi đỗ." (also used for deactivated lots seen by non-admins).</summary>
    public static NotFoundException NotFound() =>
        new(CommonErrorCodes.NotFound, "id", ParkingLotMessages.LotNotFound);
}
