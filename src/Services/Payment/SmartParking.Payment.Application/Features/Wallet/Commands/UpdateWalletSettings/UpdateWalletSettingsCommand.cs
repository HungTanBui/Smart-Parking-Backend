using MediatR;
using SmartParking.Payment.Application.DTOs;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.UpdateWalletSettings;

/// <summary>
/// Lệnh cập nhật các hạn mức giao dịch và ngưỡng cảnh báo số dư thấp của ví.
/// </summary>
public record UpdateWalletSettingsCommand(
    Guid UserId,
    decimal LowBalanceAlertThreshold,
    decimal PinFreePaymentLimit,
    decimal DailySpendingLimit) : IRequest<WalletDto>;

