using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;

/// <summary>
/// Lệnh yêu cầu gửi mã OTP để đặt lại mã PIN ví qua Email hoặc SMS.
/// </summary>
public record ForgotWalletPinCommand(
    Guid UserId,
    string Channel,
    string? Destination = null,
    string? UserEmailFromToken = null,
    string? UserFullNameFromToken = null) : IRequest<ForgotWalletPinResponseDto>;

