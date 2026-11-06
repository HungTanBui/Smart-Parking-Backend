using BCrypt.Net;
using SmartParking.Payment.Application.Common.Interfaces;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Hiện thực hóa băm và xác thực mã PIN bảo mật sử dụng thuật toán BCrypt.
/// </summary>
public class PinHasher : IPinHasher
{
    public string HashPin(string pin)
    {
        return BCrypt.Net.BCrypt.HashPassword(pin);
    }

    public bool VerifyPin(string pin, string pinHash)
    {
        if (string.IsNullOrWhiteSpace(pin) || string.IsNullOrWhiteSpace(pinHash))
        {
            return false;
        }

        try
        {
            return BCrypt.Net.BCrypt.Verify(pin, pinHash);
        }
        catch
        {
            return false;
        }
    }
}

