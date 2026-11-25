namespace SmartParking.Payment.Domain.Enums;

/// <summary>
/// Loại giao dịch biến động số dư trên ví.
/// </summary>
public enum WalletTransactionType
{
    /// <summary>
    /// Nạp tiền vào ví từ tài khoản ngân hàng hoặc cổng thanh toán.
    /// </summary>
    Topup = 1,

    /// <summary>
    /// Rút tiền từ ví về tài khoản ngân hàng.
    /// </summary>
    Withdraw = 2,

    /// <summary>
    /// Thanh toán phí gửi xe / phí đặt chỗ trực tiếp từ ví.
    /// </summary>
    Payment = 3,

    /// <summary>
    /// Hoàn trả tiền vào ví do hủy đặt chỗ hoặc giao dịch thanh toán thất bại.
    /// </summary>
    Refund = 4,

    /// <summary>
    /// Chuyển tiền từ ví cho người dùng khác trong hệ thống.
    /// </summary>
    TransferOut = 5,

    /// <summary>
    /// Nhận tiền chuyển đến từ người dùng khác trong hệ thống.
    /// </summary>
    TransferIn = 6,

    /// <summary>
    /// Điều chỉnh số dư ví có ghi nhận biến động trước và sau.
    /// </summary>
    Adjustment = 7
}
