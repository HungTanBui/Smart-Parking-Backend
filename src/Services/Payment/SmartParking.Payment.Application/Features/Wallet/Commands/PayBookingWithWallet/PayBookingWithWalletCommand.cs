using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;

/// <summary>
/// Lệnh thanh toán phí đặt chỗ (Booking/Reservation) trực tiếp từ số dư ví người dùng.
/// </summary>
public record PayBookingWithWalletCommand(
    Guid UserId,
    Guid BookingId,
    string? Pin = null,
    string? Note = null) : IRequest<PayBookingWithWalletResponseDto>;

