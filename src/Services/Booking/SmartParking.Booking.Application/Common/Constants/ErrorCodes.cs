using SmartParking.Shared.Contracts.Errors;

namespace SmartParking.Booking.Application.Common.Constants;

/// <summary>
/// Machine-readable error code constants and user-facing messages for the Booking service.
/// Follows UPPER_SNAKE_CASE naming convention.
/// </summary>
public static class ErrorCodes
{
    // ==========================================
    // 1. MACHINE-READABLE ERROR CODES
    // ==========================================
    public const string CODE_VALIDATION_FAILED = CommonErrorCodes.ValidationError;
    public const string CODE_UNEXPECTED_ERROR = CommonErrorCodes.UnexpectedError;
    public const string CODE_NOT_FOUND = CommonErrorCodes.NotFound;
    public const string CODE_CONFLICT = CommonErrorCodes.Conflict;
    public const string CODE_UNAUTHORIZED = CommonErrorCodes.Unauthorized;
    public const string CODE_FORBIDDEN = CommonErrorCodes.Forbidden;
    public const string CODE_BAD_REQUEST = CommonErrorCodes.BadRequest;

    public const string CODE_SLOT_ALREADY_RESERVED = "SLOT_ALREADY_RESERVED";
    public const string CODE_SLOT_NOT_AVAILABLE = "SLOT_NOT_AVAILABLE";
    public const string CODE_ACTIVE_RESERVATION_EXISTS = "ACTIVE_RESERVATION_EXISTS";
    public const string CODE_RESERVATION_NOT_FOUND = "RESERVATION_NOT_FOUND";
    public const string CODE_RESERVATION_CANNOT_BE_CANCELLED = "RESERVATION_CANNOT_BE_CANCELLED";
    public const string CODE_RESERVATION_ALREADY_STARTED = "RESERVATION_ALREADY_STARTED";
    public const string CODE_SLOT_TIME_CONFLICT = "SLOT_TIME_CONFLICT";
    public const string CODE_PLATE_TIME_CONFLICT = "PLATE_TIME_CONFLICT";
    public const string CODE_PLATE_CURRENTLY_PARKED = "PLATE_CURRENTLY_PARKED";
    public const string CODE_NO_SLOT_AVAILABLE = "NO_SLOT_AVAILABLE";
    public const string CODE_RESERVATION_NOT_PENDING = "RESERVATION_NOT_PENDING";
    public const string CODE_PAYMENT_NOT_COMPLETED = "PAYMENT_NOT_COMPLETED";
    public const string CODE_PAYMENT_AMOUNT_MISMATCH = "PAYMENT_AMOUNT_MISMATCH";
    public const string CODE_RESERVATION_EXPIRED_PAID = "RESERVATION_EXPIRED_PAID";
    public const string CODE_POLICY_NOT_ACCEPTED = "POLICY_NOT_ACCEPTED";
    public const string CODE_EXTENSION_NOT_FOUND = "RESERVATION_EXTENSION_NOT_FOUND";
    public const string CODE_EXTENSION_NOT_ALLOWED = "RESERVATION_EXTENSION_NOT_ALLOWED";
    public const string CODE_EXTENSION_RESERVATION_ENDED = "RESERVATION_EXTENSION_ENDED";
    public const string CODE_EXTENSION_INVALID_TIME = "RESERVATION_EXTENSION_INVALID_TIME";
    public const string CODE_EXTENSION_MAX_DURATION_EXCEEDED = "RESERVATION_EXTENSION_MAX_DURATION_EXCEEDED";
    public const string CODE_EXTENSION_AWAITING_PAYMENT_EXISTS = "RESERVATION_EXTENSION_AWAITING_PAYMENT_EXISTS";
    public const string CODE_EXTENSION_NOT_AWAITING_PAYMENT = "RESERVATION_EXTENSION_NOT_AWAITING_PAYMENT";

    public const string CODE_SUBSCRIPTION_NOT_FOUND = "SUBSCRIPTION_NOT_FOUND";
    public const string CODE_SUBSCRIPTION_ORDER_NOT_FOUND = "SUBSCRIPTION_ORDER_NOT_FOUND";
    public const string CODE_ACTIVE_SUBSCRIPTION_ORDER_EXISTS = "ACTIVE_SUBSCRIPTION_ORDER_EXISTS";
    public const string CODE_SUBSCRIPTION_PLATE_CONFLICT = "SUBSCRIPTION_PLATE_CONFLICT";
    public const string CODE_SUBSCRIPTION_NOT_RENEWABLE = "SUBSCRIPTION_NOT_RENEWABLE";
    public const string CODE_SUBSCRIPTION_CANNOT_BE_CANCELLED = "SUBSCRIPTION_CANNOT_BE_CANCELLED";
    public const string CODE_RANDOM_QUOTA_EXCEEDED = "RANDOM_QUOTA_EXCEEDED";
    public const string CODE_LOT_CAPACITY_INVALID = "LOT_CAPACITY_INVALID";
    public const string CODE_FIXED_SLOT_REQUIRED = "FIXED_SLOT_REQUIRED";
    public const string CODE_SUBSCRIPTION_FIXED_PLAN_DISABLED = "SUBSCRIPTION_FIXED_PLAN_DISABLED";
    public const string CODE_VEHICLE_SLOT_TYPE_MISMATCH = "VEHICLE_SLOT_TYPE_MISMATCH";

    // ==========================================
    // 2. USER-FACING MESSAGES
    // ==========================================
    public const string MSG_RESERVATION_PENDING_CREATED = "Tạm giữ chỗ thành công. Vui lòng thanh toán 100% tiền đỗ trong vòng 15 phút.";
    public const string MSG_RESERVATION_CANCELLED = "Hủy lượt giữ chỗ thành công.";
    public const string MSG_RESERVATION_CONFIRMED = "Xác nhận đặt chỗ thành công.";

    public const string MSG_VALIDATION_FAILED = "Dữ liệu không hợp lệ. Vui lòng kiểm tra lại.";
    public const string MSG_DATABASE_OPERATION_FAILED = "Thao tác cơ sở dữ liệu thất bại.";
    public const string MSG_UNEXPECTED_ERROR = "Đã xảy ra lỗi không mong muốn. Vui lòng thử lại sau.";

    public const string MSG_SLOT_NOT_FOUND = "Không tìm thấy thông tin ô đỗ xe.";
    public const string MSG_SLOT_ALREADY_RESERVED = "Ô đỗ này vừa có người đặt trước. Vui lòng chọn ô khác.";
    public const string MSG_SLOT_NOT_AVAILABLE = "Vị trí ô đỗ hiện không khả dụng để đặt trước.";
    public const string MSG_ACTIVE_RESERVATION_EXISTS = "Bạn đang có một lượt giữ chỗ chưa hoàn tất thanh toán. Vui lòng thanh toán hoặc hủy trước khi đặt lượt mới.";
    public const string MSG_RESERVATION_NOT_FOUND = "Không tìm thấy thông tin đặt chỗ.";
    public const string MSG_PLATE_CURRENTLY_PARKED = "Xe đang đỗ trong bãi. Vui lòng check-out trước khi đặt chỗ mới.";
    public const string MSG_PLATE_TIME_CONFLICT = "Xe này đã có lượt đặt chỗ trùng khung giờ. Vui lòng chọn giờ khác hoặc huỷ lượt cũ.";
    public const string MSG_SLOT_TIME_CONFLICT = "Ô đỗ đã có người đặt trong khung giờ này. Vui lòng chọn ô hoặc giờ khác.";
    public const string MSG_NO_SLOT_AVAILABLE = "Bãi đỗ không còn ô trống trong khung giờ này.";
    public const string MSG_RESERVATION_ALREADY_STARTED = "Lượt đặt chỗ đã đến giờ sử dụng nên không thể huỷ.";
    public const string MSG_RESERVATION_IN_CHECKIN_WINDOW = "Lượt đặt chỗ sắp đến giờ (còn dưới 15 phút) nên không thể huỷ.";
    public const string MSG_LOOKUP_NOT_ON_DUTY = "Bạn không trực tại bãi này nên không tra cứu được vé của bãi.";
    public const string MSG_LOOKUP_CRITERIA_REQUIRED = "Nhập mã vé hoặc biển số xe để tra cứu.";
    public const string MSG_RESERVATION_CANNOT_BE_CANCELLED = "Chỉ có thể hủy lượt đặt chỗ đang chờ thanh toán hoặc đã thanh toán mà chưa đến giờ sử dụng.";
    public const string MSG_RESERVATION_NOT_PENDING = "Lượt đặt chỗ này không còn chờ thanh toán.";
    public const string MSG_PAYMENT_NOT_COMPLETED = "Chưa nhận được thanh toán cho lượt đặt chỗ này. Nếu bạn vừa trả tiền, vui lòng thử lại sau ít giây.";
    public const string MSG_PAYMENT_AMOUNT_MISMATCH = "Số tiền đã thanh toán không khớp với tiền đặt chỗ. Vui lòng liên hệ hỗ trợ.";
    public const string MSG_RESERVATION_EXPIRED_PAID = "Lượt giữ chỗ đã hết hạn trước khi nhận được tiền. Chúng tôi sẽ hoàn tiền cho bạn; vui lòng liên hệ hỗ trợ nếu cần.";
    public const string MSG_POLICY_NOT_ACCEPTED = "Vui lòng đọc và đồng ý chính sách bãi đỗ trước khi đặt chỗ.";
    public const string MSG_EXTENSION_CREATED = "Gia hạn đặt chỗ thành công.";
    public const string MSG_EXTENSION_PAYMENT_CONFIRMED = "Xác nhận thanh toán gia hạn đặt chỗ thành công.";
    public const string MSG_EXTENSION_NOT_FOUND = "Không tìm thấy yêu cầu gia hạn đặt chỗ.";
    public const string MSG_EXTENSION_HOURLY_ONLY = "Chỉ hỗ trợ gia hạn lượt đặt chỗ theo giờ.";
    public const string MSG_EXTENSION_NOT_CONFIRMED = "Chỉ có thể gia hạn lượt đặt chỗ đã xác nhận.";
    public const string MSG_EXTENSION_RESERVATION_ENDED = "Đơn đã hết giờ, không gia hạn được – xe đang được chuyển sang khu vực phạt";
    public const string MSG_EXTENSION_NEW_END_NOT_LATER = "Thời gian kết thúc mới phải lớn hơn thời gian kết thúc hiện tại.";
    public const string MSG_EXTENSION_MIN_DURATION = "Thời gian gia hạn tối thiểu là 15 phút.";
    public const string MSG_EXTENSION_MAX_DURATION_EXCEEDED = "Tổng thời lượng đặt chỗ theo giờ tối đa 7 ngày; đặt dài hơn hãy chọn gói tháng.";
    public const string MSG_EXTENSION_AWAITING_PAYMENT_EXISTS = "Bạn đang có một yêu cầu gia hạn chờ thanh toán cho lượt đặt chỗ này. Vui lòng hoàn tất thanh toán trước khi gia hạn thêm.";
    public const string MSG_EXTENSION_NOT_AWAITING_PAYMENT = "Yêu cầu gia hạn này không ở trạng thái chờ thanh toán.";

    public const string MSG_SUBSCRIPTION_PENDING_CREATED = "Đăng ký vé tháng thành công. Vui lòng thanh toán trong vòng 15 phút để kích hoạt.";
    public const string MSG_SUBSCRIPTION_RENEWAL_CREATED = "Tạo yêu cầu gia hạn vé tháng thành công. Vui lòng thanh toán trong vòng 15 phút.";
    public const string MSG_SUBSCRIPTION_CONFIRMED = "Xác nhận thanh toán vé tháng thành công.";
    public const string MSG_SUBSCRIPTION_CANCELLED = "Hủy vé tháng thành công.";
    public const string MSG_SUBSCRIPTION_NOT_FOUND = "Không tìm thấy thông tin vé tháng.";
    public const string MSG_SUBSCRIPTION_ORDER_NOT_FOUND = "Không tìm thấy đơn thanh toán vé tháng.";
    public const string MSG_ACTIVE_SUBSCRIPTION_ORDER_EXISTS = "Bạn đang có một đơn vé tháng chờ thanh toán. Vui lòng thanh toán hoặc hủy trước khi tạo đơn mới.";
    public const string MSG_SUBSCRIPTION_PLATE_CONFLICT = "Biển số xe này đã có vé tháng đang hoạt động hoặc chờ thanh toán tại bãi đỗ trong khoảng thời gian đã chọn.";
    public const string MSG_SUBSCRIPTION_NOT_RENEWABLE = "Vé tháng này không thể gia hạn (chưa kích hoạt hoặc đã bị hủy).";
    public const string MSG_SUBSCRIPTION_CANNOT_BE_CANCELLED = "Chỉ có thể hủy vé tháng đang chờ thanh toán hoặc chưa đến ngày hiệu lực.";
    public const string MSG_SUBSCRIPTION_ALREADY_STARTED = "Vé tháng đã đến thời gian hiệu lực nên không thể huỷ.";
    public const string MSG_SUBSCRIPTION_IN_CHECKIN_WINDOW = "Vé tháng sắp đến thời gian hiệu lực (còn dưới 15 phút) nên không thể huỷ.";
    public const string MSG_RANDOM_QUOTA_EXCEEDED = "Bãi đỗ đã đạt giới hạn vé tháng (nhỏ hơn 30% sức chứa của bãi) trong khoảng thời gian này.";
    public const string MSG_LOT_CAPACITY_INVALID = "Bãi đỗ xe chưa cấu hình sức chứa hợp lệ hoặc hiện không có ô đỗ khả dụng cho vé tháng.";
    public const string MSG_FIXED_SLOT_REQUIRED = "Gói vé tháng chỗ cố định bắt buộc phải chọn ô đỗ (SlotId).";
    public const string MSG_SUBSCRIPTION_FIXED_PLAN_DISABLED = "Hiện tại vé tháng chỉ hỗ trợ gói chỗ ngẫu nhiên (Random).";
    public const string MSG_EV_SLOT_REQUIRES_EV_OR_HYBRID = "Ô đỗ sạc điện (EV) chỉ dành cho xe điện (EV) hoặc xe Hybrid. Vui lòng chọn xe phù hợp hoặc đổi sang ô tiêu chuẩn.";
}
