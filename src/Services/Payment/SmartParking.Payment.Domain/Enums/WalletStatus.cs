namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Trạng thái hoạt động của ví tiền người dùng.
/// </summary>
public enum WalletStatus
{
    /// <summary>
    /// Ví đang hoạt động bình thường, có thể nạp, rút và thanh toán.
    /// </summary>
    Active = 1,

    /// <summary>
    /// Ví đang bị tạm khóa (do nghi vấn gian lận hoặc yêu cầu của người dùng/admin).
    /// </summary>
    Locked = 2
}

