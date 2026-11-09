using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.UpdateWalletSettings;

/// <summary>
/// Xử lý cập nhật cài đặt hạn mức và ngưỡng cảnh báo số dư thấp của ví.
/// </summary>
public class UpdateWalletSettingsCommandHandler : IRequestHandler<UpdateWalletSettingsCommand, WalletDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<UpdateWalletSettingsCommandHandler> _logger;

    public UpdateWalletSettingsCommandHandler(
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork,
        ILogger<UpdateWalletSettingsCommandHandler> logger)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<WalletDto> Handle(UpdateWalletSettingsCommand request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            wallet = Domain.Entities.Wallet.Create(request.UserId, 0m);
            await _walletRepository.AddAsync(wallet, cancellationToken);
        }

        wallet.UpdateSettings(
            request.LowBalanceAlertThreshold,
            request.PinFreePaymentLimit,
            request.DailySpendingLimit);

        await _walletRepository.UpdateAsync(wallet, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var todaySpent = await _walletRepository.GetDailySpentAmountAsync(wallet.Id, DateTime.UtcNow.Date, cancellationToken);

        _logger.LogInformation(
            "Đã cập nhật cài đặt ví cho người dùng {UserId}: Ngưỡng số dư thấp={Threshold}, Hạn mức không PIN={PinFreeLimit}, Hạn mức ngày={DailyLimit}",
            request.UserId, wallet.LowBalanceAlertThreshold, wallet.PinFreePaymentLimit, wallet.DailySpendingLimit);

        return WalletDto.FromEntity(wallet, todaySpent);
    }
}

