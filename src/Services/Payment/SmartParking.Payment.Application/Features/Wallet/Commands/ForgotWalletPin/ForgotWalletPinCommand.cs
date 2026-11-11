using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;

/// <summary>
/// Lệnh yêu cầu gửi mã OTP để đặt lại mã PIN ví qua Email hoặc SMS.
/// </summary>
/// <param name="UserId">The wallet owner.</param>
/// <param name="Channel">"Email" or "Sms". The OTP always goes to the account's own address or phone.</param>
/// <param name="UserEmailFromToken">Email claim from the signed access token (fallback).</param>
/// <param name="UserFullNameFromToken">Full name claim from the access token.</param>
public record ForgotWalletPinCommand(
    Guid UserId,
    string Channel,
    string? UserEmailFromToken = null,
    string? UserFullNameFromToken = null) : IRequest<ForgotWalletPinResponseDto>;

