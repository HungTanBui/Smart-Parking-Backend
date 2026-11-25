using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Vehicle.Application.Common.Constants;

/// <summary>
/// Machine-readable error code constants and message imports.
/// Follows Phương án 2: UPPER_SNAKE_CASE naming convention (CODE_... and MSG_...).
/// Acts as the single source of truth for the Vehicle service.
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

    public const string CODE_PLATE_IN_USE = "VEHICLE_PLATE_IN_USE";
    public const string CODE_VEHICLE_IN_USE = "VEHICLE_IN_USE";

    // ==========================================
    // 2. IMPORT THÔNG ĐIỆP THÀNH CÔNG (SUCCESS MESSAGES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string MSG_VEHICLE_CREATED_SUCCESS = "Thêm xe thành công.";
    public const string MSG_VEHICLE_UPDATED_SUCCESS = "Cập nhật thông tin xe thành công.";
    public const string MSG_VEHICLE_DELETED_SUCCESS = "Xóa xe thành công.";
    public const string MSG_IMAGE_UPLOADED_SUCCESS = "Tải ảnh xe lên thành công.";

    // ==========================================
    // 3. IMPORT THÔNG ĐIỆP LỖI / NGOẠI LỆ (ERROR & EXCEPTION MESSAGES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string MSG_VALIDATION_FAILED = VehicleMessages.ValidationFailed;
    public const string MSG_DATABASE_OPERATION_FAILED = CommonMessages.DatabaseOperationFailed;
    public const string MSG_UNEXPECTED_ERROR = VehicleMessages.UnexpectedError;

    public const string MSG_PLATE_REQUIRED = VehicleMessages.PlateRequired;
    public const string MSG_PLATE_INVALID = VehicleMessages.PlateInvalid;
    public const string MSG_PLATE_ALREADY_REGISTERED_BY_YOU = VehicleMessages.PlateAlreadyRegisteredByYou;
    public const string MSG_PLATE_REGISTERED_BY_ANOTHER_ACCOUNT = VehicleMessages.PlateRegisteredByAnotherAccount;
    public const string MSG_MAX_VEHICLES_REACHED = VehicleMessages.MaxVehiclesReached;
    public const string MSG_VEHICLE_NOT_FOUND = VehicleMessages.VehicleNotFound;
    public const string MSG_VEHICLE_IN_USE = VehicleMessages.VehicleInUse;
    public const string MSG_IMAGE_NOT_FOUND = VehicleMessages.ImageNotFound;
    public const string MSG_IMAGE_INVALID = VehicleMessages.ImageInvalid;
    public const string MSG_CERTIFICATE_REQUIRED = VehicleMessages.CertificateRequired;
    public const string MSG_CERTIFICATE_INVALID = VehicleMessages.CertificateInvalid;
    public const string MSG_CERTIFICATE_UNREADABLE = VehicleMessages.CertificateUnreadable;

    // ==========================================
    // 4. BACKWARD COMPATIBILITY ALIASES
    // ==========================================
    public const string PlateInUse = CODE_PLATE_IN_USE;
    public const string VehicleInUse = CODE_VEHICLE_IN_USE;
    public const string ValidationFailed = CODE_VALIDATION_FAILED;
    public const string UnexpectedError = CODE_UNEXPECTED_ERROR;
    public const string NotFound = CODE_NOT_FOUND;
    public const string Conflict = CODE_CONFLICT;
    public const string Unauthorized = CODE_UNAUTHORIZED;
    public const string Forbidden = CODE_FORBIDDEN;
    public const string BadRequest = CODE_BAD_REQUEST;
}
