namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Giao diện dịch vụ gửi email thông báo và mã OTP liên quan đến ví thanh toán.
/// </summary>
public interface IWalletEmailService
{
    /// <summary>
    /// Gửi email chứa mã OTP đặt lại mã PIN bảo mật ví.
    /// </summary>
    Task SendPinResetOtpEmailAsync(string toEmail, string fullName, string otpCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gửi email cảnh báo khi số dư ví xuống dưới ngưỡng đã cài đặt.
    /// </summary>
    Task SendLowBalanceAlertEmailAsync(string toEmail, string fullName, decimal currentBalance, decimal threshold, CancellationToken cancellationToken = default);
}

