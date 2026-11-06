using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;

/// <summary>
/// Xử lý chuyển đổi trạng thái tạm khóa hoặc mở khóa ví người dùng.
/// </summary>
public class ToggleWalletLockCommandHandler : IRequestHandler<ToggleWalletLockCommand, WalletDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ToggleWalletLockCommandHandler> _logger;

    public ToggleWalletLockCommandHandler(
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork,
        ILogger<ToggleWalletLockCommandHandler> logger)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<WalletDto> Handle(ToggleWalletLockCommand request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            throw new NotFoundException(PaymentMessages.WalletNotFound);
        }

        if (request.Lock.HasValue)
        {
            if (request.Lock.Value)
            {
                wallet.Lock(request.Reason ?? "Người dùng chủ động tạm khóa ví.");
            }
            else
            {
                wallet.Unlock();
            }
        }
        else
        {
            wallet.ToggleLock(request.Reason);
        }

        await _walletRepository.UpdateAsync(wallet, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var todaySpent = await _walletRepository.GetDailySpentAmountAsync(wallet.Id, DateTime.UtcNow.Date, cancellationToken);

        _logger.LogInformation(
            "Trạng thái ví của người dùng {UserId} đã được cập nhật thành {Status}",
            request.UserId, wallet.Status);

        return WalletDto.FromEntity(wallet, todaySpent);
    }
}

