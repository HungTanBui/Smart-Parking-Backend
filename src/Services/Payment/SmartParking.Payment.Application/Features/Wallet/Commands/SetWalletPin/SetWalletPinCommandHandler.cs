using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.SetWalletPin;

/// <summary>
/// Xử lý thiết lập mã PIN bảo mật cho ví lần đầu.
/// </summary>
public class SetWalletPinCommandHandler : IRequestHandler<SetWalletPinCommand, bool>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPinHasher _pinHasher;
    private readonly ILogger<SetWalletPinCommandHandler> _logger;

    public SetWalletPinCommandHandler(
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork,
        IPinHasher pinHasher,
        ILogger<SetWalletPinCommandHandler> logger)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
        _pinHasher = pinHasher;
        _logger = logger;
    }

    public async Task<bool> Handle(SetWalletPinCommand request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            wallet = Domain.Entities.Wallet.Create(request.UserId, 0m);
            await _walletRepository.AddAsync(wallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        if (wallet.Status != WalletStatus.Active)
        {
            throw new BadRequestException(PaymentMessages.WalletLocked, ErrorCodes.CODE_WALLET_LOCKED);
        }

        if (wallet.HasPin)
        {
            throw new BadRequestException(PaymentMessages.WalletPinAlreadySet, ErrorCodes.CODE_WALLET_PIN_ALREADY_SET);
        }

        var hashedPin = _pinHasher.HashPin(request.Pin);
        wallet.SetPin(hashedPin);

        await _walletRepository.UpdateAsync(wallet, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Người dùng {UserId} thiết lập mã PIN ví thành công.", request.UserId);
        return true;
    }
}

