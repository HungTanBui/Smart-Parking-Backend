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

    // Wallet Error Codes
    public const string CODE_WALLET_NOT_FOUND = "WALLET_NOT_FOUND";
    public const string CODE_WALLET_LOCKED = "WALLET_LOCKED";
    public const string CODE_INSUFFICIENT_WALLET_BALANCE = "INSUFFICIENT_WALLET_BALANCE";
    public const string CODE_BOOKING_NOT_FOUND = "BOOKING_NOT_FOUND";
    public const string CODE_BOOKING_EXPIRED = "BOOKING_EXPIRED";
    public const string CODE_BOOKING_ALREADY_CONFIRMED = "BOOKING_ALREADY_CONFIRMED";
    public const string CODE_BOOKING_CONFIRM_FAILED = "BOOKING_CONFIRM_FAILED";
    public const string CODE_BOOKING_ALREADY_PAID = "BOOKING_ALREADY_PAID";
    public const string CODE_BOOKING_NOT_PAYABLE = "BOOKING_NOT_PAYABLE";
    public const string CODE_CASH_LOT_FORBIDDEN = "CASH_LOT_FORBIDDEN";
    public const string CODE_CASH_LOT_MISMATCH = "CASH_LOT_MISMATCH";
    public const string CODE_SESSION_NOT_FOUND = "SESSION_NOT_FOUND";
    public const string CODE_CASH_REFUND_NOT_FOUND = "CASH_REFUND_NOT_FOUND";
    public const string CODE_CASH_REFUND_ALREADY_PAID = "CASH_REFUND_ALREADY_PAID";
    public const string CODE_SESSION_ALREADY_PAID = "SESSION_ALREADY_PAID";
    public const string CODE_TOPUP_REFERENCE_INVALID = "TOPUP_REFERENCE_INVALID";
    public const string CODE_PAYMENT_TYPE_NOT_ALLOWED = "PAYMENT_TYPE_NOT_ALLOWED";
    public const string CODE_WALLET_PIN_NOT_SET = "WALLET_PIN_NOT_SET";
    public const string CODE_WALLET_PIN_ALREADY_SET = "WALLET_PIN_ALREADY_SET";
    public const string CODE_INVALID_WALLET_PIN = "INVALID_WALLET_PIN";
    public const string CODE_CANNOT_TRANSFER_TO_SELF = "CANNOT_TRANSFER_TO_SELF";
    public const string CODE_RECEIVER_WALLET_NOT_FOUND = "RECEIVER_WALLET_NOT_FOUND";
    public const string CODE_RECEIVER_WALLET_LOCKED = "RECEIVER_WALLET_LOCKED";
    public const string CODE_INVALID_WALLET_PIN_OTP = "INVALID_WALLET_PIN_OTP";
    public const string CODE_WALLET_PIN_OTP_EXPIRED = "WALLET_PIN_OTP_EXPIRED";
    public const string CODE_OTP_CHANNEL_NOT_SUPPORTED = "OTP_CHANNEL_NOT_SUPPORTED";
    public const string CODE_NO_CONTACT_INFO = "NO_CONTACT_INFO";
    public const string CODE_INVALID_OTP_FORMAT = "INVALID_OTP_FORMAT";
    public const string CODE_DAILY_SPENDING_LIMIT_EXCEEDED = "DAILY_SPENDING_LIMIT_EXCEEDED";
    public const string CODE_PIN_REQUIRED = "PIN_REQUIRED";
    public const string CODE_INVALID_SETTINGS_LIMIT = "INVALID_SETTINGS_LIMIT";
    public const string CODE_RECIPIENT_NOT_FOUND = "RECIPIENT_NOT_FOUND";
    public const string CODE_INVALID_QR_CODE = "INVALID_QR_CODE";
    public const string CODE_TOPUP_METHOD_NOT_ALLOWED = "TOPUP_METHOD_NOT_ALLOWED";
    public const string CODE_WALLET_UNLOCK_PIN_REQUIRED = "WALLET_UNLOCK_PIN_REQUIRED";
    public const string CODE_WALLET_LOCKED_BY_PIN_ATTEMPTS = "WALLET_LOCKED_BY_PIN_ATTEMPTS";
    public const string CODE_RETURN_URL_NOT_ALLOWED = "RETURN_URL_NOT_ALLOWED";

    // Receipt & VAT Invoice Error Codes
    public const string CODE_PAYMENT_NOT_COMPLETED = "PAYMENT_NOT_COMPLETED";
    public const string CODE_RECEIPT_NOT_FOUND = "RECEIPT_NOT_FOUND";
    public const string CODE_RECEIPT_ALREADY_CANCELLED = "RECEIPT_ALREADY_CANCELLED";
    public const string CODE_CANCELLATION_REASON_REQUIRED = "CANCELLATION_REASON_REQUIRED";
    public const string CODE_AUDIT_ACTION_REQUIRED = "AUDIT_ACTION_REQUIRED";
    public const string CODE_AUDIT_DETAILS_REQUIRED = "AUDIT_DETAILS_REQUIRED";
    public const string CODE_VAT_INVOICE_NOT_FOUND = "VAT_INVOICE_NOT_FOUND";
    public const string CODE_VAT_INVOICE_ALREADY_ISSUED = "VAT_INVOICE_ALREADY_ISSUED";
    public const string CODE_VAT_INVOICE_TAX_CODE_INVALID = "VAT_INVOICE_TAX_CODE_INVALID";
    public const string CODE_VAT_NOT_APPLICABLE_FOR_TOPUP = "VAT_NOT_APPLICABLE_FOR_TOPUP";
    public const string CODE_VAT_INVOICE_TYPE_CONFLICT = "VAT_INVOICE_TYPE_CONFLICT";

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

    // Wallet Success Messages
    public const string MSG_WALLET_RETRIEVED_SUCCESS = PaymentMessages.WalletRetrievedSuccess;
    public const string MSG_WALLET_TRANSACTIONS_RETRIEVED_SUCCESS = PaymentMessages.WalletTransactionsRetrievedSuccess;
    public const string MSG_WALLET_TOPUP_SUCCESS = PaymentMessages.WalletTopupSuccess;
    public const string MSG_WALLET_WITHDRAW_SUCCESS = PaymentMessages.WalletWithdrawSuccess;
    public const string MSG_WALLET_PAY_BOOKING_SUCCESS = PaymentMessages.WalletPayBookingSuccess;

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

    // Wallet Error Messages
    public const string MSG_WALLET_NOT_FOUND = PaymentMessages.WalletNotFound;
    public const string MSG_WALLET_LOCKED = PaymentMessages.WalletLocked;
    public const string MSG_INSUFFICIENT_WALLET_BALANCE = PaymentMessages.InsufficientWalletBalance;
    public const string MSG_INVALID_WITHDRAW_AMOUNT = PaymentMessages.InvalidWithdrawAmount;
    public const string MSG_INVALID_TOPUP_AMOUNT = PaymentMessages.InvalidTopupAmount;
    public const string MSG_BANK_INFO_REQUIRED = PaymentMessages.BankInfoRequired;
    public const string MSG_BOOKING_NOT_FOUND = PaymentMessages.BookingNotFound;
    public const string MSG_BOOKING_ALREADY_CONFIRMED = PaymentMessages.BookingAlreadyConfirmed;
    public const string MSG_BOOKING_EXPIRED = PaymentMessages.BookingExpired;
    public const string MSG_BOOKING_CONFIRM_FAILED = PaymentMessages.BookingConfirmFailed;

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

    public const string PaymentNotCompleted = CODE_PAYMENT_NOT_COMPLETED;
    public const string ReceiptNotFound = CODE_RECEIPT_NOT_FOUND;
    public const string ReceiptAlreadyCancelled = CODE_RECEIPT_ALREADY_CANCELLED;
    public const string CancellationReasonRequired = CODE_CANCELLATION_REASON_REQUIRED;
    public const string AuditActionRequired = CODE_AUDIT_ACTION_REQUIRED;
    public const string AuditDetailsRequired = CODE_AUDIT_DETAILS_REQUIRED;
    public const string VatInvoiceNotFound = CODE_VAT_INVOICE_NOT_FOUND;
    public const string VatInvoiceAlreadyIssued = CODE_VAT_INVOICE_ALREADY_ISSUED;
    public const string VatInvoiceTaxCodeInvalid = CODE_VAT_INVOICE_TAX_CODE_INVALID;
}
