using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Payment.Application.Common.Constants;

/// <summary>
/// Machine-readable error code constants and message imports.
/// Follows Phương án 2: UPPER_SNAKE_CASE naming convention (CODE_... and MSG_...).
/// Acts as the single source of truth for the Payment service.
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

    public const string CODE_PAYMENT_NOT_FOUND = "PAYMENT_NOT_FOUND";
    public const string CODE_PAYMENT_ALREADY_COMPLETED = "PAYMENT_ALREADY_COMPLETED";
    public const string CODE_PAYMENT_FAILED = "PAYMENT_FAILED";
    public const string CODE_PAYMENT_CANCELLED = "PAYMENT_CANCELLED";
    public const string CODE_PAYMENT_AMOUNT_INVALID = "PAYMENT_AMOUNT_INVALID";
    public const string CODE_PAYMENT_METHOD_NOT_SUPPORTED = "PAYMENT_METHOD_NOT_SUPPORTED";

    public const string CODE_VNPAY_SIGNATURE_INVALID = "VNPAY_SIGNATURE_INVALID";
    public const string CODE_VNPAY_ORDER_NOT_FOUND = "VNPAY_ORDER_NOT_FOUND";
    public const string CODE_VNPAY_AMOUNT_MISMATCH = "VNPAY_AMOUNT_MISMATCH";
    public const string CODE_VNPAY_ORDER_ALREADY_CONFIRMED = "VNPAY_ORDER_ALREADY_CONFIRMED";
    public const string CODE_VNPAY_GATEWAY_ERROR = "VNPAY_GATEWAY_ERROR";

    public const string CODE_PAYOS_SIGNATURE_INVALID = "PAYOS_SIGNATURE_INVALID";
    public const string CODE_PAYOS_ORDER_NOT_FOUND = "PAYOS_ORDER_NOT_FOUND";
    public const string CODE_PAYOS_AMOUNT_MISMATCH = "PAYOS_AMOUNT_MISMATCH";
    public const string CODE_PAYOS_ORDER_ALREADY_CONFIRMED = "PAYOS_ORDER_ALREADY_CONFIRMED";
    public const string CODE_PAYOS_GATEWAY_ERROR = "PAYOS_GATEWAY_ERROR";

    public const string CODE_DEBT_PAYMENT_NOT_FOUND = "DEBT_PAYMENT_NOT_FOUND";
    public const string CODE_DEBT_PAYMENT_METHOD_INVALID = "DEBT_PAYMENT_METHOD_INVALID";
    public const string CODE_SESSION_ID_REQUIRED = "SESSION_ID_REQUIRED";
    public const string CODE_LICENSE_PLATE_REQUIRED = "LICENSE_PLATE_REQUIRED";

    // ==========================================
    // 2. IMPORT THÔNG ĐIỆP THÀNH CÔNG (SUCCESS MESSAGES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string MSG_PAYMENT_URL_CREATED_SUCCESS = PaymentMessages.PaymentUrlCreatedSuccess;
    public const string MSG_PAYMENT_PROCESSED_SUCCESS = PaymentMessages.PaymentProcessedSuccess;
    public const string MSG_PAYMENT_RETRIEVED_SUCCESS = PaymentMessages.PaymentRetrievedSuccess;
    public const string MSG_PAYMENT_HISTORY_RETRIEVED_SUCCESS = PaymentMessages.PaymentHistoryRetrievedSuccess;
    public const string MSG_VNPAY_IPN_SUCCESS = PaymentMessages.VnpayIpnSuccess;
    public const string MSG_VNPAY_RETURN_SUCCESS = PaymentMessages.VnpayReturnSuccess;
    public const string MSG_PAYOS_URL_CREATED_SUCCESS = PaymentMessages.PayosUrlCreatedSuccess;
    public const string MSG_PAYOS_WEBHOOK_SUCCESS = PaymentMessages.PayosWebhookSuccess;
    public const string MSG_DEBT_PAYMENT_URL_CREATED_SUCCESS = PaymentMessages.DebtPaymentUrlCreatedSuccess;
    public const string MSG_DEBT_PAYMENT_RETRIEVED_SUCCESS = PaymentMessages.DebtPaymentRetrievedSuccess;

    // ==========================================
    // 3. IMPORT THÔNG ĐIỆP LỖI / NGOẠI LỆ (ERROR & EXCEPTION MESSAGES - UPPER_SNAKE_CASE)
    // ==========================================
    public const string MSG_VALIDATION_FAILED = PaymentMessages.ValidationFailed;
    public const string MSG_DATABASE_OPERATION_FAILED = CommonMessages.DatabaseOperationFailed;
    public const string MSG_UNEXPECTED_ERROR = PaymentMessages.InternalServerError;

    public const string MSG_PAYMENT_NOT_FOUND = PaymentMessages.PaymentNotFound;
    public const string MSG_DEBT_PAYMENT_NOT_FOUND = PaymentMessages.DebtPaymentNotFound;
    public const string MSG_SESSION_ID_REQUIRED = PaymentMessages.SessionIdRequired;
    public const string MSG_LICENSE_PLATE_REQUIRED = PaymentMessages.LicensePlateRequired;
    public const string MSG_DEBT_AMOUNT_MUST_BE_POSITIVE = PaymentMessages.DebtAmountMustBePositive;
    public const string MSG_DEBT_PAYMENT_METHOD_INVALID = PaymentMessages.DebtPaymentMethodInvalid;
    public const string MSG_PAYMENT_AMOUNT_MUST_BE_POSITIVE = PaymentMessages.PaymentAmountMustBePositive;
    public const string MSG_ORDER_INFO_REQUIRED = PaymentMessages.OrderInfoRequired;
    public const string MSG_ORDER_INFO_MAX_LENGTH = PaymentMessages.OrderInfoMaxLength;
    public const string MSG_PAYMENT_ALREADY_COMPLETED = PaymentMessages.PaymentAlreadyCompleted;
    public const string MSG_PAYMENT_METHOD_NOT_SUPPORTED = PaymentMessages.PaymentMethodNotSupported;
    public const string MSG_VNPAY_SIGNATURE_INVALID = PaymentMessages.VnpaySignatureInvalid;
    public const string MSG_VNPAY_AMOUNT_MISMATCH = PaymentMessages.VnpayAmountMismatch;
    public const string MSG_PAYOS_SIGNATURE_INVALID = PaymentMessages.PayosSignatureInvalid;
    public const string MSG_PAYOS_AMOUNT_MISMATCH = PaymentMessages.PayosAmountMismatch;
    public const string MSG_PAYOS_ORDER_NOT_FOUND = PaymentMessages.PayosOrderNotFound;
    public const string MSG_UNAUTHORIZED_ACCESS = PaymentMessages.UnauthorizedAccess;
    public const string MSG_FORBIDDEN_ACCESS = PaymentMessages.ForbiddenAccess;

    // ==========================================
    // 4. BACKWARD COMPATIBILITY ALIASES
    // ==========================================
    public const string ValidationFailed = CODE_VALIDATION_FAILED;
    public const string UnexpectedError = CODE_UNEXPECTED_ERROR;
    public const string NotFound = CODE_NOT_FOUND;
    public const string Conflict = CODE_CONFLICT;
    public const string Unauthorized = CODE_UNAUTHORIZED;
    public const string Forbidden = CODE_FORBIDDEN;
    public const string BadRequest = CODE_BAD_REQUEST;

    public const string PaymentNotFound = CODE_PAYMENT_NOT_FOUND;
    public const string PaymentAlreadyCompleted = CODE_PAYMENT_ALREADY_COMPLETED;
    public const string PaymentFailed = CODE_PAYMENT_FAILED;
    public const string PaymentCancelled = CODE_PAYMENT_CANCELLED;
    public const string PaymentAmountInvalid = CODE_PAYMENT_AMOUNT_INVALID;
    public const string PaymentMethodNotSupported = CODE_PAYMENT_METHOD_NOT_SUPPORTED;

    public const string VnpaySignatureInvalid = CODE_VNPAY_SIGNATURE_INVALID;
    public const string VnpayOrderNotFound = CODE_VNPAY_ORDER_NOT_FOUND;
    public const string VnpayAmountMismatch = CODE_VNPAY_AMOUNT_MISMATCH;
    public const string VnpayOrderAlreadyConfirmed = CODE_VNPAY_ORDER_ALREADY_CONFIRMED;
    public const string VnpayGatewayError = CODE_VNPAY_GATEWAY_ERROR;

    public const string PayosSignatureInvalid = CODE_PAYOS_SIGNATURE_INVALID;
    public const string PayosOrderNotFound = CODE_PAYOS_ORDER_NOT_FOUND;
    public const string PayosAmountMismatch = CODE_PAYOS_AMOUNT_MISMATCH;
    public const string PayosOrderAlreadyConfirmed = CODE_PAYOS_ORDER_ALREADY_CONFIRMED;
    public const string PayosGatewayError = CODE_PAYOS_GATEWAY_ERROR;

    public const string DebtPaymentNotFound = CODE_DEBT_PAYMENT_NOT_FOUND;
    public const string DebtPaymentMethodInvalid = CODE_DEBT_PAYMENT_METHOD_INVALID;
    public const string SessionIdRequired = CODE_SESSION_ID_REQUIRED;
    public const string LicensePlateRequired = CODE_LICENSE_PLATE_REQUIRED;
}
