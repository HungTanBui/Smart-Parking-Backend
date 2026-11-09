using MediatR;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.SetWalletPin;

/// <summary>
/// Lệnh thiết lập mã PIN bảo mật cho ví lần đầu.
/// </summary>
public record SetWalletPinCommand(
    Guid UserId,
    string Pin,
    string ConfirmPin) : IRequest<bool>;

