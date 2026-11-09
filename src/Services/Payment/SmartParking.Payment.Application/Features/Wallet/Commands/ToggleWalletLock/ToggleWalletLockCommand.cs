using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;

/// <summary>
/// Lệnh chuyển đổi trạng thái tạm khóa / mở khóa ví của người dùng.
/// </summary>
public record ToggleWalletLockCommand(
    Guid UserId,
    bool? Lock = null,
    string? Reason = null) : IRequest<WalletDto>;

