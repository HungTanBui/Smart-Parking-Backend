using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Session.Application.Common.Constants;

/// <summary>
/// Machine-readable error code constants and message imports.
/// Follows Phương án 2: UPPER_SNAKE_CASE naming convention (CODE_... and MSG_...).
/// Acts as the single source of truth for the Session service.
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

    public const string CODE_STAFF_NOT_ASSIGNED_TO_LOT = "STAFF_NOT_ASSIGNED_TO_LOT";
    public const string CODE_LOT_ID_REQUIRED = "LOT_ID_REQUIRED";
    public const string CODE_LOT_NOT_MANAGED_BY_USER = "LOT_NOT_MANAGED_BY_USER";
    public const string CODE_PLATE_MISMATCH = "PLATE_MISMATCH";
    public const string CODE_INVALID_IMAGE_FORMAT = "INVALID_IMAGE_FORMAT";
    public const string CODE_EXIT_CODE_REQUIRED = "EXIT_CODE_REQUIRED";
    public const string CODE_EXIT_CODE_MISMATCH = "EXIT_CODE_MISMATCH";

    // ==========================================
    // 2. IMPORT THÔNG ĐIỆP THÀNH CÔNG (SUCCESS MESSAGES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string MSG_CHECK_IN_SUCCESS = SessionMessages.CheckInSuccess;
    public const string MSG_CHECK_OUT_SUCCESS = SessionMessages.CheckOutSuccess;
    public const string MSG_RECOGNITION_SUCCESS = SessionMessages.RecognitionSuccess;

    // ==========================================
    // 3. IMPORT THÔNG ĐIỆP LỖI / NGOẠI LỆ (ERROR & EXCEPTION MESSAGES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string MSG_VALIDATION_FAILED = SessionMessages.ValidationFailed;
    public const string MSG_DATABASE_OPERATION_FAILED = CommonMessages.DatabaseOperationFailed;
    public const string MSG_UNEXPECTED_ERROR = SessionMessages.InternalServerError;

    public const string MSG_SESSION_NOT_FOUND = SessionMessages.SessionNotFound;
    public const string MSG_SESSION_DETAIL_NOT_FOUND = SessionMessages.SessionDetailNotFound;
    public const string MSG_SESSION_IMAGE_NOT_FOUND = SessionMessages.SessionImageNotFound;
    public const string MSG_INVALID_IMAGE_UPLOAD = SessionMessages.InvalidImageUpload;
    public const string MSG_PLATE_ALREADY_ACTIVE = SessionMessages.PlateAlreadyActive;
    public const string MSG_SLOT_ALREADY_OCCUPIED = SessionMessages.SlotAlreadyOccupied;
    public const string MSG_STAFF_NOT_ASSIGNED_TO_LOT = SessionMessages.StaffNotAssignedToLot;
    public const string MSG_FORBIDDEN = SessionMessages.Forbidden;

    // ==========================================
    // 4. BACKWARD COMPATIBILITY ALIASES
    // ==========================================
    public const string StaffNotAssignedToLot = CODE_STAFF_NOT_ASSIGNED_TO_LOT;
    public const string LotIdRequired = CODE_LOT_ID_REQUIRED;
    public const string LotNotManagedByUser = CODE_LOT_NOT_MANAGED_BY_USER;
    public const string PlateMismatch = CODE_PLATE_MISMATCH;
    public const string InvalidImageFormat = CODE_INVALID_IMAGE_FORMAT;
    public const string ExitCodeRequired = CODE_EXIT_CODE_REQUIRED;
    public const string ExitCodeMismatch = CODE_EXIT_CODE_MISMATCH;
    public const string ValidationFailed = CODE_VALIDATION_FAILED;
    public const string UnexpectedError = CODE_UNEXPECTED_ERROR;
    public const string NotFound = CODE_NOT_FOUND;
    public const string Conflict = CODE_CONFLICT;
    public const string Unauthorized = CODE_UNAUTHORIZED;
    public const string Forbidden = CODE_FORBIDDEN;
    public const string BadRequest = CODE_BAD_REQUEST;
}
