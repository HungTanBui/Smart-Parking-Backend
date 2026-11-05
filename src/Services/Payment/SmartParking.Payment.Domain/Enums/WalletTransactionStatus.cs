namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Trạng thái xử lý của một giao dịch ví.
/// </summary>
public enum WalletTransactionStatus
{
    /// <summary>
    /// Giao dịch đang chờ xử lý (ví dụ chờ duyệt rút tiền hoặc chờ cổng phản hồi).
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Giao dịch đã xử lý thành công và số dư ví đã được cập nhật.
    /// </summary>
    Completed = 1,

    /// <summary>
    /// Giao dịch thất bại do lỗi hệ thống hoặc không đủ số dư.
    /// </summary>
    Failed = 2,

    /// <summary>
    /// Giao dịch đã bị hủy bỏ bởi người dùng hoặc hệ thống.
    /// </summary>
    Cancelled = 3
}

