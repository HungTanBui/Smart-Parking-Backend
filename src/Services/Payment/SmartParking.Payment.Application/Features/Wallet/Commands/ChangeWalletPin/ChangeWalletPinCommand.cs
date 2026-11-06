using MediatR;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ChangeWalletPin;

/// <summary>
/// Lệnh thay đổi mã PIN bảo mật của ví.
/// </summary>
public record ChangeWalletPinCommand(
    Guid UserId,
    string OldPin,
    string NewPin,
    string ConfirmNewPin) : IRequest<bool>;

