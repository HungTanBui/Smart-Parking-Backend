using System.Text.Json.Serialization;
using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Application.DTOs;

/// <summary>
/// DTO biểu diễn thông tin tổng quan và số dư của ví người dùng (tinh gọn, loại bỏ metadata kỹ thuật thừa).
/// </summary>
public record WalletDto(
    Guid Id,
    decimal Balance,
    string Currency,
    string Status,
    bool HasPin,
    decimal LowBalanceAlertThreshold,
    decimal PinFreePaymentLimit,
    decimal DailySpendingLimit,
    decimal TodaySpent,
    bool IsLowBalance,
    DateTime CreatedAt,
    int LoyaltyPoints = 0,
    int LifetimeLoyaltyPoints = 0,
    string LoyaltyTier = "Standard")
{
    public static WalletDto FromEntity(Wallet wallet, decimal todaySpent = 0m) =>
        new(
            wallet.Id,
            wallet.Balance,
            wallet.Currency,
            wallet.Status.ToString(),
            wallet.HasPin,
            wallet.LowBalanceAlertThreshold,
            wallet.PinFreePaymentLimit,
            wallet.DailySpendingLimit,
            todaySpent,
            wallet.IsLowBalance,
            wallet.CreatedAt,
            wallet.LoyaltyPoints,
            wallet.LifetimeLoyaltyPoints,
            wallet.LoyaltyTier.ToString());
}

/// <summary>
/// DTO biểu diễn một giao dịch biến động số dư trên ví (tinh gọn, bỏ walletId/userId lặp lại, ẩn các trường null).
/// </summary>
public record WalletTransactionDto(
    Guid Id,
    string TransactionType,
    decimal Amount,
    decimal BalanceBefore,
    decimal BalanceAfter,
    string Status,
    string Description,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ReferenceId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? BankName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? BankAccountNumber,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? BankAccountHolder,
    DateTime CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Guid? PaymentId = null)
{
    /// <summary>
    /// Maps a <see cref="WalletTransaction"/> domain entity to <see cref="WalletTransactionDto"/>.
    /// </summary>
    /// <param name="tx">Wallet transaction entity.</param>
    /// <returns>Mapped wallet transaction DTO.</returns>
    public static WalletTransactionDto FromEntity(WalletTransaction tx) =>
        FromEntity(tx, null);

    /// <summary>
    /// Maps a <see cref="WalletTransaction"/> domain entity with its linked <see cref="PaymentTransaction"/> ID.
    /// </summary>
    /// <param name="tx">Wallet transaction entity.</param>
    /// <param name="paymentId">Resolved PaymentTransaction primary key GUID, if available.</param>
    /// <returns>Mapped wallet transaction DTO.</returns>
    public static WalletTransactionDto FromEntity(WalletTransaction tx, Guid? paymentId) =>
        new(
            tx.Id,
            tx.TransactionType.ToString(),
            tx.Amount,
            tx.BalanceBefore,
            tx.BalanceAfter,
            tx.Status.ToString(),
            tx.Description,
            tx.ReferenceId,
            tx.BankName,
            tx.BankAccountNumber,
            tx.BankAccountHolder,
            tx.CreatedAt,
            paymentId);
}

/// <summary>
/// DTO kết quả phân trang lịch sử giao dịch ví.
/// </summary>
public record PagedWalletTransactionsDto(
    IReadOnlyList<WalletTransactionDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages);

/// <summary>
/// Request nạp tiền vào ví.
/// </summary>
public class TopupWalletRequest
{
    /// <summary>
    /// Số tiền nạp vào ví (VND), tối thiểu 10,000 VND.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Phương thức nạp tiền: "Vnpay" hoặc "Payos" ("Direct" chỉ dành cho Admin).
    /// </summary>
    public string PaymentMethod { get; set; } = string.Empty;

    /// <summary>
    /// Nội dung hoặc ghi chú nạp tiền.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// URL redirect của client sau khi thanh toán cổng hoàn tất (dùng cho Vnpay / Payos).
    /// </summary>
    public string? ReturnUrl { get; set; }

    /// <summary>
    /// URL redirect của client khi hủy thanh toán trên cổng (dùng cho Payos).
    /// </summary>
    public string? CancelUrl { get; set; }
}

/// <summary>
/// Response sau khi gửi yêu cầu nạp tiền vào ví (tinh gọn, bỏ message trùng lặp với envelope).
/// </summary>
public record TopupWalletResponseDto(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Guid? TransactionId,
    string PaymentMethod,
    decimal Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    decimal? CurrentBalance,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? PaymentUrl,
    string Status);

/// <summary>
/// Request rút tiền từ ví về tài khoản ngân hàng.
/// </summary>
public class WithdrawWalletRequest
{
    /// <summary>
    /// Số tiền muốn rút (VND), tối thiểu 50,000 VND.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Tên ngân hàng thụ hưởng (ví dụ: Vietcombank, MB Bank, Techcombank,...).
    /// </summary>
    public string BankName { get; set; } = string.Empty;

    /// <summary>
    /// Số tài khoản ngân hàng thụ hưởng.
    /// </summary>
    public string BankAccountNumber { get; set; } = string.Empty;

    /// <summary>
    /// Tên chủ tài khoản thụ hưởng (viết hoa không dấu hoặc có dấu).
    /// </summary>
    public string BankAccountHolder { get; set; } = string.Empty;

    /// <summary>
    /// Mã PIN bảo mật ví gồm 6 chữ số để xác thực thao tác rút tiền.
    /// </summary>
    public string Pin { get; set; } = string.Empty;

    /// <summary>
    /// Ghi chú rút tiền.
    /// </summary>
    public string? Note { get; set; }
}

/// <summary>
/// Response kết quả rút tiền từ ví (tinh gọn, bỏ message trùng lặp với envelope).
/// </summary>
public record WithdrawWalletResponseDto(
    Guid TransactionId,
    decimal Amount,
    decimal RemainingBalance,
    string BankName,
    string BankAccountNumber,
    string BankAccountHolder,
    string Status,
    DateTime CreatedAt);

/// <summary>
/// Request thanh toán tiền đặt trước chỗ đỗ (Booking/Reservation) trực tiếp từ ví.
/// </summary>
public class PayBookingWithWalletRequest
{
    /// <summary>
    /// Mã GUID của lượt đặt chỗ (Reservation / Booking ID).
    /// </summary>
    public Guid BookingId { get; set; }

    /// <summary>
    /// Mã PIN bảo mật ví 6 chữ số (chỉ bắt buộc khi số tiền thanh toán vượt quá hạn mức thanh toán không cần PIN).
    /// </summary>
    public string? Pin { get; set; }

    /// <summary>
    /// Ghi chú thanh toán tùy chọn.
    /// </summary>
    public string? Note { get; set; }
}

/// <summary>
/// Response kết quả thanh toán đặt chỗ trực tiếp từ ví (tinh gọn, bỏ message trùng lặp với envelope).
/// </summary>
public record PayBookingWithWalletResponseDto(
    Guid PaymentId,
    Guid BookingId,
    string BookingCode,
    decimal AmountPaid,
    decimal RemainingBalance,
    string Status,
    DateTime PaidAt,
    bool IsLowBalance = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? LowBalanceAlert = null);

/// <summary>
/// Request thiết lập mã PIN bảo mật cho ví lần đầu.
/// </summary>
public class SetWalletPinRequest
{
    /// <summary>
    /// Mã PIN mới gồm 6 chữ số.
    /// </summary>
    public string Pin { get; set; } = string.Empty;

    /// <summary>
    /// Xác nhận lại mã PIN mới.
    /// </summary>
    public string ConfirmPin { get; set; } = string.Empty;
}

/// <summary>
/// Request thay đổi mã PIN ví.
/// </summary>
public class ChangeWalletPinRequest
{
    /// <summary>
    /// Mã PIN cũ hiện tại.
    /// </summary>
    public string OldPin { get; set; } = string.Empty;

    /// <summary>
    /// Mã PIN mới gồm 6 chữ số (khác mã PIN cũ).
    /// </summary>
    public string NewPin { get; set; } = string.Empty;

    /// <summary>
    /// Xác nhận lại mã PIN mới.
    /// </summary>
    public string ConfirmNewPin { get; set; } = string.Empty;
}

/// <summary>
/// Request chuyển tiền từ ví sang người dùng khác trong hệ thống (qua UserId hoặc Số điện thoại).
/// </summary>
public class TransferWalletRequest
{
    /// <summary>
    /// Mã định danh người nhận (UserId) - tùy chọn nếu truyền ReceiverPhone.
    /// </summary>
    public Guid? ReceiverUserId { get; set; }

    /// <summary>
    /// Số điện thoại người nhận trong hệ thống SPACEIN - tùy chọn nếu truyền ReceiverUserId.
    /// </summary>
    public string? ReceiverPhone { get; set; }

    /// <summary>
    /// Số tiền chuyển (VND), tối thiểu 10,000 VND.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Mã PIN bảo mật ví 6 chữ số của người gửi để xác thực giao dịch.
    /// </summary>
    public string Pin { get; set; } = string.Empty;

    /// <summary>
    /// Nội dung hoặc lời nhắn chuyển tiền.
    /// </summary>
    public string? Note { get; set; }
}

/// <summary>
/// Response kết quả chuyển tiền ví (tinh gọn, chuẩn REST).
/// </summary>
public record TransferWalletResponseDto(
    Guid TransactionId,
    Guid ReceiverUserId,
    decimal Amount,
    decimal RemainingBalance,
    string Status,
    DateTime CreatedAt,
    bool IsLowBalance = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? LowBalanceAlert = null);

/// <summary>
/// Request yêu cầu gửi mã OTP khi quên mã PIN ví.
/// </summary>
public class ForgotWalletPinRequest
{
    /// <summary>
    /// Kênh nhận mã OTP: "Email" hoặc "Sms" (mặc định: "Email").
    /// </summary>
    public string Channel { get; set; } = "Email";
}

/// <summary>
/// Response sau khi gửi mã OTP đặt lại mã PIN (tinh gọn, chuẩn REST).
/// </summary>
public record ForgotWalletPinResponseDto(
    string Channel,
    string SentTo,
    int ExpiresInSeconds,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? DevOtp = null);

/// <summary>
/// Request đặt lại mã PIN mới bằng mã OTP xác thực đã nhận qua Email hoặc SMS.
/// </summary>
public class ResetWalletPinRequest
{
    /// <summary>
    /// Mã OTP gồm 6 chữ số đã nhận qua Email hoặc SMS.
    /// </summary>
    public string Otp { get; set; } = string.Empty;

    /// <summary>
    /// Mã PIN ví mới gồm 6 chữ số.
    /// </summary>
    public string NewPin { get; set; } = string.Empty;

    /// <summary>
    /// Xác nhận lại mã PIN ví mới.
    /// </summary>
    public string ConfirmNewPin { get; set; } = string.Empty;
}

/// <summary>
/// Request cập nhật các hạn mức ví và ngưỡng cảnh báo số dư thấp.
/// </summary>
public class UpdateWalletSettingsRequest
{
    /// <summary>
    /// Ngưỡng cảnh báo số dư thấp (VND), ví dụ: 30000, 50000, 100000.
    /// </summary>
    public decimal LowBalanceAlertThreshold { get; set; } = 50000m;

    /// <summary>
    /// Hạn mức thanh toán không cần dùng mã PIN (VND / giao dịch), ví dụ: 500000, 1000000, 2000000.
    /// </summary>
    public decimal PinFreePaymentLimit { get; set; } = 1000000m;

    /// <summary>
    /// Hạn mức chi tiêu tối đa trong 1 ngày (VND / ngày), ví dụ: 2000000, 5000000, 10000000.
    /// </summary>
    public decimal DailySpendingLimit { get; set; } = 5000000m;
}

/// <summary>
/// Request tạm khóa hoặc mở khóa ví người dùng.
/// </summary>
public class ToggleWalletLockRequest
{
    /// <summary>
    /// Trạng thái khóa mong muốn (true: tạm khóa, false: mở khóa). Nếu để trống sẽ đảo trạng thái hiện tại.
    /// </summary>
    public bool? Lock { get; set; }

    /// <summary>
    /// Lý do tạm khóa / mở khóa ví (tùy chọn).
    /// </summary>
    public string? Reason { get; set; }

    /// <summary>
    /// Mã PIN ví 6 số, bắt buộc khi mở khóa ví đã thiết lập PIN.
    /// </summary>
    public string? Pin { get; set; }
}

/// <summary>
/// DTO chứa thông tin mã Static QR riêng của ví người dùng để nhận tiền nội bộ SPACEIN.
/// </summary>
public record WalletQrDto(
    Guid WalletId,
    Guid UserId,
    string UserName,
    string CardNumber,
    string QrData,
    string QrUrl);

/// <summary>
/// DTO thông tin người thụ hưởng khi tra cứu qua Số điện thoại hoặc quét mã QR.
/// </summary>
/// <remarks>Only masked contact data is returned, so the lookup cannot be used to harvest phone numbers or names.</remarks>
public record WalletRecipientDto(
    Guid UserId,
    string FullName,
    string MaskedPhone,
    bool IsWalletActive);

/// <summary>
/// Request giải mã mã QR nhận tiền để xác định người thụ hưởng.
/// </summary>
public class ResolveQrRequest
{
    /// <summary>
    /// Chuỗi dữ liệu mã QR quét được từ camera hoặc hình ảnh.
    /// </summary>
    public string QrData { get; set; } = string.Empty;
}
