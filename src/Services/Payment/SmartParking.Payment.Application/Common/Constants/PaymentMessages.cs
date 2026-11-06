namespace SmartParking.Payment.Application.Common.Constants;

/// <summary>
/// Centralized Vietnamese message strings for Payment service operations.
/// Every message shown to end users is in Vietnamese and provides clear guidance.
/// </summary>
public static class PaymentMessages
{
    // Success Messages
    public const string PaymentUrlCreatedSuccess = "Tạo liên kết thanh toán thành công.";
    public const string PaymentProcessedSuccess = "Xử lý thanh toán thành công.";
    public const string PaymentRetrievedSuccess = "Lấy thông tin giao dịch thanh toán thành công.";
    public const string PaymentHistoryRetrievedSuccess = "Lấy lịch sử giao dịch thanh toán thành công.";
    public const string VnpayIpnSuccess = "Xác nhận kết quả thanh toán từ VNPAY thành công.";
    public const string VnpayReturnSuccess = "Xử lý kết quả giao dịch thanh toán VNPAY thành công.";
    public const string PayosUrlCreatedSuccess = "Tạo liên kết thanh toán PayOS VietQR thành công.";
    public const string PayosWebhookSuccess = "Xác nhận kết quả thanh toán từ PayOS thành công.";
    public const string DebtPaymentUrlCreatedSuccess = "Tạo liên kết thanh toán nợ thành công.";
    public const string DebtPaymentRetrievedSuccess = "Lấy thông tin thanh toán nợ thành công.";

    // Failure / Error Messages
    public const string PaymentNotFound = "Không tìm thấy thông tin giao dịch thanh toán.";
    public const string DebtPaymentNotFound = "Không tìm thấy giao dịch thanh toán nợ cho phiên được yêu cầu.";
    public const string SessionIdRequired = "Mã phiên gửi xe không được để trống.";
    public const string LicensePlateRequired = "Biển số xe không được để trống.";
    public const string DebtAmountMustBePositive = "Số tiền thanh toán nợ phải lớn hơn 0.";
    public const string DebtPaymentMethodInvalid = "Phương thức thanh toán nợ phải là PayOS hoặc VNPAY.";
    public const string NetworkTimeoutAfterRetry = "Hủy do mất kết nối mạng sau 3 lần thử lại.";
    public const string PaymentExpiredTimeout = "Giao dịch thanh toán hết hạn sau 15 phút.";
    public const string PaymentAmountMustBePositive = "Số tiền thanh toán phải lớn hơn 0.";
    public const string OrderInfoRequired = "Nội dung thanh toán không được để trống.";
    public const string OrderInfoMaxLength = "Nội dung thanh toán không vượt quá 255 ký tự.";
    public const string PaymentAlreadyCompleted = "Giao dịch thanh toán này đã được xác nhận hoàn tất trước đó.";
    public const string PaymentMethodNotSupported = "Phương thức thanh toán yêu cầu chưa được hỗ trợ.";
    public const string VnpaySignatureInvalid = "Chữ ký bảo mật VNPAY (checksum) không hợp lệ.";
    public const string VnpayAmountMismatch = "Số tiền thanh toán từ VNPAY không khớp với số tiền của đơn hàng.";
    public const string PayosSignatureInvalid = "Chữ ký bảo mật PayOS không hợp lệ.";
    public const string PayosAmountMismatch = "Số tiền thanh toán từ PayOS không khớp với số tiền của đơn hàng.";
    public const string PayosOrderNotFound = "Không tìm thấy mã đơn hàng PayOS tương ứng.";
    public const string UnauthorizedAccess = "Bạn chưa đăng nhập hoặc phiên làm việc đã hết hạn.";
    public const string ForbiddenAccess = "Bạn không có quyền thực hiện thao tác này.";
    public const string InternalServerError = "Đã xảy ra lỗi trong quá trình xử lý giao dịch. Vui lòng thử lại sau.";
    public const string ValidationFailed = "Dữ liệu đầu vào không hợp lệ. Vui lòng kiểm tra lại.";
}
