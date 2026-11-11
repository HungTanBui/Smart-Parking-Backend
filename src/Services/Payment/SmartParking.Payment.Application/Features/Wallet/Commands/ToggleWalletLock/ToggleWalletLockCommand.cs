using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;

/// <summary>
/// Lệnh chuyển đổi trạng thái tạm khóa / mở khóa ví của người dùng.
/// </summary>
/// <param name="UserId">The wallet owner.</param>
/// <param name="Lock">True to lock, false to unlock, null to toggle.</param>
/// <param name="Reason">Optional reason.</param>
/// <param name="Pin">Wallet PIN, required to unlock a wallet that has a PIN.</param>
public record ToggleWalletLockCommand(
    Guid UserId,
    bool? Lock = null,
    string? Reason = null,
    string? Pin = null) : IRequest<WalletDto>;

