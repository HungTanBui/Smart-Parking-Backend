namespace SmartParking.Payment.Application.Common.Constants;

/// <summary>
/// Centralized Vietnamese message strings for Payment and Wallet service operations.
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

    // Wallet Success Messages
    public const string WalletRetrievedSuccess = "Lấy thông tin ví thành công.";
    public const string WalletTransactionsRetrievedSuccess = "Lấy lịch sử giao dịch ví thành công.";
    public const string WalletTopupSuccess = "Nạp tiền vào ví thành công.";
    public const string WalletWithdrawSuccess = "Rút tiền từ ví thành công.";
    public const string WalletPayBookingSuccess = "Thanh toán đặt chỗ bằng ví thành công.";
    public const string WalletPinSetSuccess = "Thiết lập mã PIN ví thành công.";
    public const string WalletPinChangedSuccess = "Đổi mã PIN ví thành công.";
    public const string WalletPinResetSuccess = "Đặt lại mã PIN ví thành công. Bạn đã có thể sử dụng mã PIN mới.";
    public const string WalletPinOtpSentSuccess = "Mã OTP xác thực đặt lại mã PIN đã được gửi thành công.";
    public const string WalletTransferSuccess = "Chuyển tiền ví thành công.";
    public const string WalletSettingsUpdatedSuccess = "Cập nhật cài đặt và hạn mức ví thành công.";
    public const string WalletLockStatusUpdatedSuccess = "Cập nhật trạng thái khóa ví thành công.";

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

    // Wallet Failure / Error Messages
    public const string WalletNotFound = "Không tìm thấy ví người dùng.";
    public const string WalletLocked = "Ví của bạn đang bị tạm khóa. Vui lòng liên hệ hỗ trợ.";
    public const string InsufficientWalletBalance = "Số dư ví không đủ để thực hiện giao dịch.";
    public const string InvalidWithdrawAmount = "Số tiền rút không hợp lệ (tối thiểu 50,000 VND).";
    public const string InvalidTopupAmount = "Số tiền nạp không hợp lệ (tối thiểu 10,000 VND).";
    public const string TopupMethodNotAllowed = "Phương thức nạp tiền không hợp lệ. Vui lòng chọn VNPAY hoặc PayOS.";
    public const string WalletUnlockPinRequired = "Vui lòng nhập mã PIN ví để mở khóa.";
    public const string WalletLockedByPinAttempts = "Ví bị khóa do nhập sai mã PIN quá số lần cho phép. Vui lòng dùng chức năng Quên mã PIN để đặt lại mã PIN và mở khóa ví.";
    public const string InvalidUnlockPin = "Mã PIN không chính xác. Bạn còn {0} lần thử.";
    public const string AmountTooLarge = "Số tiền vượt quá giới hạn cho phép (tối đa 1.000.000.000 VND).";
    public const string AmountMustBeWholeNumber = "Số tiền phải là số nguyên VND, không có phần lẻ.";
    public const string GatewayAmountTooSmall = "Số tiền thanh toán tối thiểu là 5.000 VND.";
    public const string ReturnUrlNotAllowed = "Địa chỉ quay lại sau thanh toán không hợp lệ.";
    public const string BankInfoRequired = "Vui lòng nhập đầy đủ thông tin ngân hàng thụ hưởng.";
    public const string BookingAlreadyPaid = "Lượt đặt chỗ này đã được thanh toán.";
    public const string BookingNotPayable = "Lượt đặt chỗ không còn ở trạng thái chờ thanh toán.";
    public const string BookingAmountMismatch = "Số tiền thanh toán không khớp với giá lượt đặt chỗ.";
    public const string TopupReferenceInvalid = "Nạp ví chỉ được tham chiếu tới ví của chính bạn.";
    public const string PaymentTypeNotAllowed = "Loại thanh toán này không hỗ trợ thanh toán trực tuyến.";
    public const string BookingNotFound = "Không tìm thấy thông tin lượt đặt chỗ.";
    public const string BookingAlreadyConfirmed = "Lượt đặt chỗ này đã được thanh toán hoặc xác nhận trước đó.";
    public const string BookingExpired = "Lượt đặt chỗ đã quá hạn tạm giữ 15 phút và không thể thanh toán.";
    public const string CashPaymentRecordedSuccess = "Ghi nhận thanh toán tiền mặt thành công.";
    public const string CashOrderReferenceRequired = "Mã đơn cần thu tiền mặt không hợp lệ.";
    public const string CashPaymentTypeInvalid = "Thu tiền mặt chỉ áp dụng cho tiền đặt chỗ hoặc phí phiên gửi xe.";
    public const string CashLotRequired = "Vui lòng chọn bãi xe nơi thu tiền mặt.";
    public const string CashNoteTooLong = "Ghi chú tối đa 200 ký tự.";
    public const string CashLotForbidden = "Bạn không phụ trách bãi xe này nên không thể ghi nhận thu tiền mặt.";
    public const string CashLotMismatch = "Lượt đặt chỗ thuộc bãi xe khác với bãi xe đã chọn.";
    public const string SessionNotFound = "Không tìm thấy phiên gửi xe để thu tiền mặt.";
    public const string SessionLotMismatch = "Phiên gửi xe thuộc bãi xe khác với bãi xe đã chọn.";
    public const string SessionAmountMismatch = "Số tiền không khớp với phí của phiên gửi xe.";
    public const string CashRefundNotFound = "Không tìm thấy khoản hoàn tiền mặt.";
    public const string CashRefundAlreadyPaid = "Khoản hoàn tiền mặt này đã được chi trả.";
    public const string CashRefundPaidOutSuccess = "Đã ghi nhận chi trả tiền mặt cho khách.";
    public const string CashRefundsRetrievedSuccess = "Lấy danh sách hoàn tiền mặt thành công.";
    public const string SessionAlreadyPaid = "Phiên gửi xe này đã được thanh toán.";
    public const string BookingConfirmFailed = "Không thể xác nhận đặt chỗ với hệ thống bãi xe. Vui lòng liên hệ hỗ trợ.";
    public const string WalletPinNotSet = "Ví chưa thiết lập mã PIN. Vui lòng tạo mã PIN trước khi thực hiện giao dịch.";
    public const string WalletPinAlreadySet = "Ví đã có mã PIN. Vui lòng sử dụng chức năng đổi mã PIN.";
    public const string InvalidWalletPin = "Mã PIN không chính xác.";
    public const string InvalidPinFormat = "Mã PIN phải gồm đúng 6 chữ số.";
    public const string PinConfirmationMismatch = "Mã PIN xác nhận không khớp.";
    public const string NewPinMustBeDifferent = "Mã PIN mới không được trùng với mã PIN cũ.";
    public const string CannotTransferToSelf = "Không thể tự chuyển tiền cho chính mình.";
    public const string ReceiverWalletNotFound = "Không tìm thấy ví của người nhận.";
    public const string ReceiverWalletLocked = "Ví của người nhận đang bị tạm khóa.";
    public const string InvalidTransferAmount = "Số tiền chuyển không hợp lệ (tối thiểu 10,000 VND).";
    public const string InvalidWalletPinOtp = "Mã OTP không chính xác. Bạn còn {0} lần thử.";
    public const string WalletPinOtpExpired = "Mã OTP không tồn tại hoặc đã hết hạn. Vui lòng yêu cầu mã mới.";
    public const string OtpChannelNotSupported = "Kênh gửi OTP không được hỗ trợ. Vui lòng chọn 'Email' hoặc 'Sms'.";
    public const string NoContactInfoFound = "Không tìm thấy thông tin Email hoặc Số điện thoại để gửi mã OTP.";
    public const string InvalidOtpFormat = "Mã OTP phải gồm đúng 6 chữ số.";
    public const string DailySpendingLimitExceeded = "Giao dịch vượt quá hạn mức chi tiêu tối đa trong ngày ({0:N0} VND). Hôm nay bạn đã chi tiêu {1:N0} VND.";
    public const string PinRequiredForAmount = "Giao dịch ({0:N0} VND) vượt quá hạn mức thanh toán không cần PIN ({1:N0} VND). Vui lòng nhập mã PIN ví để xác thực.";
    public const string LowBalanceAlertFormat = "Số dư ví hiện tại ({0:N0} VND) đã xuống dưới ngưỡng cảnh báo ({1:N0} VND). Vui lòng nạp thêm tiền để không gián đoạn giao dịch.";
    public const string InvalidSettingsLimit = "Hạn mức cài đặt phải lớn hơn hoặc bằng 0.";
    public const string WalletQrFetchedSuccess = "Lấy mã QR ví thành công.";
    public const string RecipientFoundSuccess = "Tìm thấy thông tin người nhận.";
    public const string RecipientNotFound = "Không tìm thấy người dùng nhận tiền trong hệ thống.";
    public const string InvalidQrCode = "Mã QR ví không hợp lệ hoặc không đúng định dạng.";
    public const string ReceiverPhoneOrIdRequired = "Vui lòng nhập số điện thoại hoặc chọn người nhận.";

    // ==========================================
    // Receipt & VAT Invoice Messages
    // ==========================================
    public const string ReceiptCreatedSuccess = "Biên nhận thanh toán đã được tạo thành công.";
    public const string ReceiptCancelledSuccess = "Biên nhận thanh toán đã được hủy bỏ thành công.";
    public const string ReceiptRetrievedSuccess = "Lấy thông tin biên lai thanh toán thành công.";
    public const string VatInvoiceCreatedSuccess = "Phát hành hóa đơn VAT thành công.";
    public const string VatInvoiceRetrievedSuccess = "Lấy thông tin hóa đơn VAT thành công.";
    public const string InvoiceAuditsRetrievedSuccess = "Lấy danh sách log kiểm toán hóa đơn thành công.";
    public const string InvoiceAuditRecordedSuccess = "Đã ghi nhận log kiểm toán chứng từ thành công.";
    public const string VatInvoiceEmailSentSuccess = "Hóa đơn điện tử VAT đã được gửi thành công đến email người mua.";

    public const string PaymentNotCompleted = "Giao dịch thanh toán chưa hoàn tất thành công, không thể xuất biên lai hoặc hóa đơn VAT.";
    public const string ReceiptNotFound = "Không tìm thấy biên lai thanh toán cho giao dịch này.";
    public const string ReceiptAlreadyCancelled = "Biên nhận thanh toán này đã bị hủy bỏ trước đó.";
    public const string CancellationReasonRequired = "Lý do hủy biên nhận không được để trống (tối thiểu 5 ký tự).";
    public const string AuditActionRequired = "Hành động kiểm toán không được để trống.";
    public const string AuditDetailsRequired = "Chi tiết kiểm toán không được để trống.";
    public const string VatInvoiceNotFound = "Không tìm thấy hóa đơn VAT cho giao dịch này.";
    public const string VatInvoiceAlreadyIssued = "Giao dịch thanh toán này đã được phát hành hóa đơn VAT trước đó.";
    public const string BuyerCompanyNameRequired = "Tên công ty/đơn vị mua hàng không được để trống.";
    public const string BuyerTaxCodeRequired = "Mã số thuế bên mua không được để trống.";
    public const string BuyerTaxCodeInvalid = "Mã số thuế không hợp lệ. Mã số thuế phải gồm 10 hoặc 13 chữ số (ví dụ: 0312345678 hoặc 0312345678-001).";
    public const string BuyerAddressRequired = "Địa chỉ công ty bên mua không được để trống.";
    public const string BuyerEmailRequired = "Email nhận hóa đơn không được để trống.";
    public const string BuyerEmailInvalid = "Định dạng email nhận hóa đơn không hợp lệ.";
    public const string InvoiceTypeInvalid = "Loại hóa đơn không hợp lệ (chỉ hỗ trợ Khách lẻ 'Individual' hoặc Doanh nghiệp 'Corporate').";
    public const string BuyerPhoneRequired = "Số điện thoại người mua không được để trống đối với phiếu VAT khách lẻ.";
    public const string BuyerPhoneInvalid = "Số điện thoại Việt Nam không hợp lệ (ví dụ: 0901234567 hoặc +84901234567).";
    public const string BuyerCitizenIdInvalid = "Số CCCD không hợp lệ (nếu nhập phải gồm đúng 12 chữ số).";
    public const string VatNotApplicableForTopup = "Giao dịch nạp tiền vào ví không áp dụng thuế VAT và không hỗ trợ xuất hóa đơn VAT.";
    public const string VatInvoiceTypeConflict = "Giao dịch này đã được xuất hóa đơn VAT ở phân loại khác và không thể chuyển đổi loại hóa đơn.";
}
