using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;

/// <summary>
/// Xử lý chuyển đổi trạng thái tạm khóa hoặc mở khóa ví người dùng.
/// </summary>
public class ToggleWalletLockCommandHandler : IRequestHandler<ToggleWalletLockCommand, WalletDto>
{
    /// <summary>
    /// Wrong-PIN count at which the wallet is locked (same threshold as <c>Wallet.RecordFailedPinAttempt</c>).
    /// </summary>
    public const int MaxFailedPinAttempts = 5;

    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPinHasher _pinHasher;
    private readonly ILogger<ToggleWalletLockCommandHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ToggleWalletLockCommandHandler"/> class.
    /// </summary>
    /// <param name="walletRepository">The wallet repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="pinHasher">PIN hasher used to verify the unlock PIN.</param>
    /// <param name="logger">The logger.</param>
    public ToggleWalletLockCommandHandler(
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork,
        IPinHasher pinHasher,
        ILogger<ToggleWalletLockCommandHandler> logger)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
        _pinHasher = pinHasher;
        _logger = logger;
    }

    /// <summary>
    /// Locks or unlocks the wallet. Locking needs no PIN; unlocking needs the correct PIN, and a wallet locked
    /// by too many wrong PINs can only be reopened through the forgot-PIN flow.
    /// </summary>
    /// <param name="request">The lock command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated wallet.</returns>
    public async Task<WalletDto> Handle(ToggleWalletLockCommand request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            throw new NotFoundException(PaymentMessages.WalletNotFound);
        }

        var wantsLock = request.Lock ?? wallet.Status == WalletStatus.Active;

        if (wantsLock)
        {
            wallet.Lock(request.Reason ?? "Người dùng chủ động tạm khóa ví.");
        }
        else if (wallet.Status != WalletStatus.Active)
        {
            await EnsureCanUnlockAsync(wallet, request.Pin, cancellationToken);
            wallet.Unlock();
        }

        await _walletRepository.UpdateAsync(wallet, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var todaySpent = await _walletRepository.GetDailySpentAmountAsync(wallet.Id, DateTime.UtcNow.Date, cancellationToken);

        _logger.LogInformation(
            "Trạng thái ví của người dùng {UserId} đã được cập nhật thành {Status}",
            request.UserId, wallet.Status);

        return WalletDto.FromEntity(wallet, todaySpent);
    }

    private async Task EnsureCanUnlockAsync(Domain.Entities.Wallet wallet, string? pin, CancellationToken cancellationToken)
    {
        // Reopening a wallet locked by wrong PINs here would let an attacker keep guessing the PIN forever.
        if (wallet.FailedPinAttempts >= MaxFailedPinAttempts)
        {
            throw new BadRequestException(PaymentMessages.WalletLockedByPinAttempts, ErrorCodes.CODE_WALLET_LOCKED_BY_PIN_ATTEMPTS);
        }

        if (!wallet.HasPin)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(pin))
        {
            throw new BadRequestException(PaymentMessages.WalletUnlockPinRequired, ErrorCodes.CODE_WALLET_UNLOCK_PIN_REQUIRED);
        }

        if (!_pinHasher.VerifyPin(pin, wallet.PinHash!))
        {
            wallet.RecordFailedPinAttempt(MaxFailedPinAttempts);
            await _walletRepository.UpdateAsync(wallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            if (wallet.FailedPinAttempts >= MaxFailedPinAttempts)
            {
                throw new BadRequestException(PaymentMessages.WalletLockedByPinAttempts, ErrorCodes.CODE_WALLET_LOCKED_BY_PIN_ATTEMPTS);
            }

            var remaining = MaxFailedPinAttempts - wallet.FailedPinAttempts;
            throw new BadRequestException(string.Format(PaymentMessages.InvalidUnlockPin, remaining), ErrorCodes.CODE_INVALID_WALLET_PIN);
        }

        wallet.ResetFailedPinAttempts();
    }
}

