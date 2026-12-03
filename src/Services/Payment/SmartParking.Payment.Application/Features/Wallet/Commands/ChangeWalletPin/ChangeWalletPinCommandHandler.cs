using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ChangeWalletPin;

/// <summary>
/// Xử lý đổi mã PIN ví người dùng.
/// </summary>
public class ChangeWalletPinCommandHandler : IRequestHandler<ChangeWalletPinCommand, bool>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPinHasher _pinHasher;
    private readonly ILogger<ChangeWalletPinCommandHandler> _logger;

    public ChangeWalletPinCommandHandler(
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork,
        IPinHasher pinHasher,
        ILogger<ChangeWalletPinCommandHandler> logger)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
        _pinHasher = pinHasher;
        _logger = logger;
    }

    /// <summary>
    /// Validates the user's current wallet PIN and updates it to the new PIN.
    /// </summary>
    /// <param name="request">The command containing the user identifier, current PIN, and new PIN.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see langword="true"/> when the wallet PIN is changed successfully.</returns>
    public async Task<bool> Handle(ChangeWalletPinCommand request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            throw new NotFoundException(PaymentMessages.WalletNotFound, ErrorCodes.CODE_WALLET_NOT_FOUND);
        }

        if (wallet.Status != WalletStatus.Active)
        {
            throw new BadRequestException(PaymentMessages.WalletLocked, ErrorCodes.CODE_WALLET_LOCKED);
        }

        if (!wallet.HasPin)
        {
            throw new BadRequestException(PaymentMessages.WalletPinNotSet, ErrorCodes.CODE_WALLET_PIN_NOT_SET);
        }

        var isOldPinValid = _pinHasher.VerifyPin(request.OldPin, wallet.PinHash!);
        if (!isOldPinValid)
        {
            wallet.RecordFailedPinAttempt();
            await _walletRepository.UpdateAsync(wallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var remainingAttempts = Math.Max(0, 5 - wallet.FailedPinAttempts);
            var errorMsg = wallet.Status == WalletStatus.Locked
                ? PaymentMessages.WalletLocked
                : $"Mã PIN cũ không chính xác. Bạn còn {remainingAttempts} lần thử.";

            throw new BadRequestException(errorMsg, ErrorCodes.CODE_INVALID_WALLET_PIN);
        }

        wallet.ResetFailedPinAttempts();
        var hashedNewPin = _pinHasher.HashPin(request.NewPin);
        wallet.ChangePin(hashedNewPin);

        await _walletRepository.UpdateAsync(wallet, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Người dùng {UserId} đổi mã PIN ví thành công.", request.UserId);
        return true;
    }
}

