namespace SmartParking.Booking.Domain.Enums;

/// <summary>
/// Trạng thái của một lượt đặt chỗ trước (Reservation).
/// </summary>
public enum ReservationStatus : byte
{
    /// <summary>
    /// Đang tạm giữ trong 15 phút chờ khách hàng thanh toán 100% tiền bãi đỗ.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Đã thanh toán 100% tiền bãi đỗ thành công, vị trí đỗ được bảo đảm.
    /// </summary>
    Confirmed = 1,

    /// <summary>
    /// Người dùng hoặc hệ thống chủ động hủy trước khi check-in.
    /// </summary>
    Cancelled = 2,

    /// <summary>
    /// Quá 15 phút giữ chỗ mà chưa hoàn tất thanh toán, hệ thống tự động giải phóng ô đỗ.
    /// </summary>
    Expired = 3,

    /// <summary>
    /// Xe đã check-in vào bãi, phiên gửi xe thực tế bắt đầu.
    /// </summary>
    Completed = 4,

    /// <summary>
    /// Lỗi trong quá trình giữ chỗ hoặc xử lý đặt chỗ.
    /// </summary>
    Failed = 5
}
