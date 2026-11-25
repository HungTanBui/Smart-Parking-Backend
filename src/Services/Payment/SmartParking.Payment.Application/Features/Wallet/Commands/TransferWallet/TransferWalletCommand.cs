using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.TransferWallet;

/// <summary>
/// Lệnh chuyển tiền từ ví người dùng hiện tại sang người dùng khác trong hệ thống (qua UserId hoặc Số điện thoại).
/// </summary>
public record TransferWalletCommand(
    Guid SenderUserId,
    Guid? ReceiverUserId,
    decimal Amount,
    string Pin,
    string? Note = null,
    string? ReceiverPhone = null) : IRequest<TransferWalletResponseDto>;
