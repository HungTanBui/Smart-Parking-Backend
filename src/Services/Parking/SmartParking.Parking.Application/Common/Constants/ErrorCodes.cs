using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Parking.Application.Common.Constants;

/// <summary>
/// Machine-readable error code constants and message imports.
/// Follows Phương án 2: UPPER_SNAKE_CASE naming convention (CODE_... and MSG_...).
/// Acts as the single source of truth for the Parking service.
/// </summary>
public static class ErrorCodes
{
    // ==========================================
    // 1. MÃ LỖI ĐỊNH DANH (MACHINE-READABLE ERROR CODES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string CODE_VALIDATION_FAILED = CommonErrorCodes.ValidationError;
    public const string CODE_UNEXPECTED_ERROR = CommonErrorCodes.UnexpectedError;
    public const string CODE_NOT_FOUND = CommonErrorCodes.NotFound;
    public const string CODE_CONFLICT = CommonErrorCodes.Conflict;
    public const string CODE_UNAUTHORIZED = CommonErrorCodes.Unauthorized;
    public const string CODE_FORBIDDEN = CommonErrorCodes.Forbidden;
    public const string CODE_BAD_REQUEST = CommonErrorCodes.BadRequest;
    public const string CODE_STAFF_ALREADY_ASSIGNED = "STAFF_ALREADY_ASSIGNED";
    public const string CODE_SLOT_ALREADY_RESERVED = "SLOT_ALREADY_RESERVED";
    public const string CODE_SLOT_NOT_AVAILABLE = "SLOT_NOT_AVAILABLE";
    public const string CODE_ACTIVE_RESERVATION_EXISTS = "ACTIVE_RESERVATION_EXISTS";
    public const string CODE_RESERVATION_NOT_FOUND = "RESERVATION_NOT_FOUND";
    public const string CODE_RESERVATION_CANNOT_BE_CANCELLED = "RESERVATION_CANNOT_BE_CANCELLED";
    public const string CODE_SLOT_TIME_CONFLICT = "SLOT_TIME_CONFLICT";
    public const string CODE_NO_SLOT_AVAILABLE = "NO_SLOT_AVAILABLE";
    public const string CODE_RESERVATION_ALREADY_CANCELLED = "RESERVATION_ALREADY_CANCELLED";
    public const string CODE_RESERVATION_EXPIRED = "RESERVATION_EXPIRED";
    public const string CODE_RESERVATION_ALREADY_COMPLETED = "RESERVATION_ALREADY_COMPLETED";
    public const string CODE_RESERVATION_TIME_PASSED = "RESERVATION_TIME_PASSED";

    // ==========================================
    // 2. IMPORT THÔNG ĐIỆP THÀNH CÔNG (SUCCESS MESSAGES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string MSG_PARKING_LOT_CREATED = ParkingLotMessages.Created;
    public const string MSG_PARKING_LOT_UPDATED = ParkingLotMessages.Updated;
    public const string MSG_PARKING_LOT_STATUS_CHANGED = ParkingLotMessages.StatusChanged;
    public const string MSG_PARKING_LOT_DEACTIVATED = ParkingLotMessages.Deactivated;
    public const string MSG_PARKING_LOT_ACTIVATED = ParkingLotMessages.Activated;
    public const string MSG_MANAGER_ASSIGNED = ParkingLotMessages.ManagerAssigned;
    public const string MSG_MANAGER_REMOVED = ParkingLotMessages.ManagerRemoved;
    public const string MSG_RESERVATION_PENDING_CREATED = "Tạm giữ chỗ thành công. Vui lòng thanh toán 100% tiền đỗ trong vòng 15 phút.";
    public const string MSG_RESERVATION_CANCELLED = "Hủy lượt giữ chỗ thành công.";
    public const string MSG_RESERVATION_CANCEL_FULL_REFUND = "Hủy chỗ thành công. Số tiền được hoàn lại 100%.";
    public const string MSG_RESERVATION_CANCEL_NO_REFUND = "Hủy chỗ thành công. Rất tiếc, booking này không được hoàn tiền do hủy sát giờ (<1h).";
    public const string MSG_RESERVATION_ALREADY_CANCELLED = "Lượt đặt chỗ này đã được hủy trước đó.";
    public const string MSG_RESERVATION_EXPIRED = "Lượt đặt chỗ đã hết hạn giữ chỗ và không thể hủy.";
    public const string MSG_RESERVATION_ALREADY_COMPLETED = "Lượt đặt chỗ đã hoàn thành sử dụng và không thể hủy.";
    public const string MSG_RESERVATION_TIME_PASSED = "Lượt đặt chỗ đã kết thúc thời gian và không thể hủy.";

    // ==========================================
    // 3. IMPORT THÔNG ĐIỆP LỖI / NGOẠI LỆ (ERROR & EXCEPTION MESSAGES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string MSG_VALIDATION_FAILED = CommonMessages.ValidationFailed;
    public const string MSG_DATABASE_OPERATION_FAILED = CommonMessages.DatabaseOperationFailed;
    public const string MSG_UNEXPECTED_ERROR = CommonMessages.UnexpectedError;

    public const string MSG_LOT_NOT_FOUND = ParkingLotMessages.LotNotFound;
    public const string MSG_CODE_EXISTS = ParkingLotMessages.CodeExists;
    public const string MSG_NAME_ADDRESS_EXISTS = ParkingLotMessages.NameAddressExists;
    public const string MSG_STATUS_UNCHANGED = ParkingLotMessages.StatusUnchanged;
    public const string MSG_ALREADY_INACTIVE = ParkingLotMessages.AlreadyInactive;
    public const string MSG_ALREADY_ACTIVE = ParkingLotMessages.AlreadyActive;
    public const string MSG_STAFF_ALREADY_ASSIGNED = ParkingLotMessages.StaffAssignedToLot;
    public const string MSG_STAFF_NOT_ASSIGNED_TO_LOT = ParkingLotMessages.StaffNotAssignedToLot;
    public const string MSG_SLOT_NOT_FOUND = ParkingLotMessages.SlotNotFound;
    public const string MSG_SLOT_ALREADY_RESERVED = "Ô đỗ này vừa có người đặt trước. Vui lòng chọn ô khác.";
    public const string MSG_SLOT_NOT_AVAILABLE = "Vị trí ô đỗ hiện không khả dụng để đặt trước.";
    public const string MSG_ACTIVE_RESERVATION_EXISTS = "Bạn đang có một lượt giữ chỗ chưa hoàn tất thanh toán. Vui lòng thanh toán hoặc hủy trước khi đặt lượt mới.";
    public const string MSG_RESERVATION_NOT_FOUND = "Không tìm thấy thông tin đặt chỗ.";
    public const string MSG_SLOT_TIME_CONFLICT = "Ô đỗ đã có người đặt trong khung giờ này. Vui lòng chọn ô hoặc giờ khác.";
    public const string MSG_NO_SLOT_AVAILABLE = "Bãi đỗ không còn ô trống trong khung giờ này.";
    public const string MSG_RESERVATION_CANNOT_BE_CANCELLED = "Chỉ có thể hủy lượt đặt chỗ khi đang ở trạng thái chờ thanh toán.";

    // ==========================================
    // 4. BACKWARD COMPATIBILITY ALIASES
    // ==========================================
    public const string StaffAlreadyAssigned = CODE_STAFF_ALREADY_ASSIGNED;
    public const string ValidationFailed = CODE_VALIDATION_FAILED;
    public const string UnexpectedError = CODE_UNEXPECTED_ERROR;
    public const string NotFound = CODE_NOT_FOUND;
    public const string Conflict = CODE_CONFLICT;
    public const string Unauthorized = CODE_UNAUTHORIZED;
    public const string Forbidden = CODE_FORBIDDEN;
    public const string BadRequest = CODE_BAD_REQUEST;
}
