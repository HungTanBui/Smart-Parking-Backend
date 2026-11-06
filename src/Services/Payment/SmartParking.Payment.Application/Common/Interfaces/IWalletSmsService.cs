namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Giao diện dịch vụ gửi tin nhắn SMS chứa mã OTP bảo mật ví đến số điện thoại người dùng.
/// </summary>
public interface IWalletSmsService
{
    /// <summary>
    /// Gửi tin nhắn SMS chứa mã OTP đặt lại mã PIN ví.
    /// </summary>
    Task SendPinResetOtpSmsAsync(string phoneNumber, string otpCode, CancellationToken cancellationToken = default);
}

