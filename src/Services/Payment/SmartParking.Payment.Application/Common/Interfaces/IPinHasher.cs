namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Service băm và xác thực mã PIN bảo mật cho các giao dịch ví nhạy cảm (rút tiền, chuyển tiền).
/// </summary>
public interface IPinHasher
{
    /// <summary>
    /// Băm mã PIN sang chuỗi băm bảo mật BCrypt.
    /// </summary>
    /// <param name="pin">Mã PIN thô.</param>
    /// <returns>Chuỗi hash BCrypt.</returns>
    string HashPin(string pin);

    /// <summary>
    /// Kiểm tra mã PIN thô có khớp với chuỗi băm đã lưu hay không.
    /// </summary>
    /// <param name="pin">Mã PIN thô.</param>
    /// <param name="pinHash">Chuỗi hash đã lưu.</param>
    /// <returns>True nếu hợp lệ, ngược lại False.</returns>
    bool VerifyPin(string pin, string pinHash);
}

