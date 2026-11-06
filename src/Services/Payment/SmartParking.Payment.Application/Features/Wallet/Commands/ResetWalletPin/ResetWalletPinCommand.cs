using MediatR;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ResetWalletPin;

/// <summary>
/// Lệnh đặt lại mã PIN ví bằng mã OTP xác thực.
/// </summary>
public record ResetWalletPinCommand(
    Guid UserId,
    string Otp,
    string NewPin,
    string ConfirmNewPin) : IRequest<bool>;

