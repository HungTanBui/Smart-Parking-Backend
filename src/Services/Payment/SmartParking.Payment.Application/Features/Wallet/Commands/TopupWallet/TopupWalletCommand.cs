using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;

/// <summary>
/// Lệnh nạp tiền vào ví người dùng (hỗ trợ nạp trực tiếp hoặc khởi tạo thanh toán qua cổng VNPAY / PayOS).
/// </summary>
public record TopupWalletCommand(
    Guid UserId,
    decimal Amount,
    string PaymentMethod = "Direct",
    string? Description = null,
    string? ReturnUrl = null,
    string? CancelUrl = null,
    string? IpAddress = null) : IRequest<TopupWalletResponseDto>;

