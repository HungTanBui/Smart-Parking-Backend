using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.WithdrawWallet;

/// <summary>
/// Lệnh rút tiền từ ví người dùng về tài khoản ngân hàng (yêu cầu mã PIN xác thực).
/// </summary>
public record WithdrawWalletCommand(
    Guid UserId,
    decimal Amount,
    string BankName,
    string BankAccountNumber,
    string BankAccountHolder,
    string Pin,
    string? Note = null) : IRequest<WithdrawWalletResponseDto>;
