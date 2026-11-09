namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Giao diện quản lý lưu trữ và xác thực mã OTP bảo mật ví (đặt lại mã PIN, giao dịch lớn).
/// </summary>
public interface IWalletOtpService
{
    /// <summary>
    /// Lưu mã OTP cho người dùng với thời hạn hết hạn cụ thể (mặc định 10 phút) và đặt lại số lần nhập sai.
    /// </summary>
    Task SaveOtpAsync(Guid userId, string otp, TimeSpan expiry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Xác thực mã OTP và hủy mã nếu chính xác. Nếu sai, tăng bộ đếm số lần thử thất bại.
    /// </summary>
    /// <returns>True nếu mã OTP chính xác và còn hạn; False nếu không đúng hoặc hết hạn.</returns>
    Task<bool> ValidateAndConsumeOtpAsync(Guid userId, string otp, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy số lần thử còn lại trước khi mã OTP bị khóa (tối đa 5 lần).
    /// </summary>
    Task<int> GetRemainingAttemptsAsync(Guid userId, CancellationToken cancellationToken = default);
}

