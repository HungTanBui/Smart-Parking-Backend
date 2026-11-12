using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;

/// <summary>
/// Lệnh nạp tiền vào ví người dùng (hỗ trợ nạp trực tiếp hoặc khởi tạo thanh toán qua cổng VNPAY / PayOS).
/// </summary>
/// <param name="UserId">The wallet owner.</param>
/// <param name="Amount">Top-up amount in whole VND.</param>
/// <param name="PaymentMethod">"Vnpay" or "Payos"; "Direct" is accepted only when <paramref name="IsAdmin"/> is true.</param>
/// <param name="Description">Optional note.</param>
/// <param name="ReturnUrl">Optional gateway return URL (must be an allowed origin).</param>
/// <param name="CancelUrl">Optional gateway cancel URL (must be an allowed origin).</param>
/// <param name="IpAddress">Client IP for VNPAY.</param>
/// <param name="IsAdmin">True when the caller is an administrator.</param>
public record TopupWalletCommand(
    Guid UserId,
    decimal Amount,
    string PaymentMethod,
    string? Description = null,
    string? ReturnUrl = null,
    string? CancelUrl = null,
    string? IpAddress = null,
    bool IsAdmin = false) : IRequest<TopupWalletResponseDto>;

