using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.ResetWalletPin;

/// <summary>
/// Xử lý đặt lại mã PIN ví bằng mã OTP xác thực và tự động mở khóa ví nếu đang bị tạm khóa.
/// </summary>
public class ResetWalletPinCommandHandler : IRequestHandler<ResetWalletPinCommand, bool>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IWalletOtpService _otpService;
    private readonly IPinHasher _pinHasher;
    private readonly ILogger<ResetWalletPinCommandHandler> _logger;

    public ResetWalletPinCommandHandler(
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork,
        IWalletOtpService otpService,
        IPinHasher pinHasher,
        ILogger<ResetWalletPinCommandHandler> logger)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
        _otpService = otpService;
        _pinHasher = pinHasher;
        _logger = logger;
    }

    /// <summary>
    /// Verifies the OTP, resets the user's wallet PIN, and unlocks the wallet if it was locked.
    /// </summary>
    /// <param name="request">The command containing the user identifier, OTP code, and new PIN.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see langword="true"/> when the wallet PIN is reset successfully.</returns>
    public async Task<bool> Handle(ResetWalletPinCommand request, CancellationToken cancellationToken)
    {
        var wallet = await _walletRepository.GetByUserIdAsync(request.UserId, cancellationToken);
        if (wallet == null)
        {
            throw new NotFoundException(PaymentMessages.WalletNotFound, ErrorCodes.CODE_WALLET_NOT_FOUND);
        }

        // 1. Xác thực mã OTP
        var isOtpValid = await _otpService.ValidateAndConsumeOtpAsync(request.UserId, request.Otp, cancellationToken);
        if (!isOtpValid)
        {
            var remainingAttempts = await _otpService.GetRemainingAttemptsAsync(request.UserId, cancellationToken);
            if (remainingAttempts <= 0)
            {
                throw new BadRequestException(PaymentMessages.WalletPinOtpExpired, ErrorCodes.CODE_WALLET_PIN_OTP_EXPIRED);
            }

            var errorMsg = string.Format(PaymentMessages.InvalidWalletPinOtp, remainingAttempts);
            throw new BadRequestException(errorMsg, ErrorCodes.CODE_INVALID_WALLET_PIN_OTP);
        }

        // 2. Băm mã PIN mới
        var hashedNewPin = _pinHasher.HashPin(request.NewPin);

        // 3. Reset số lần nhập sai và tự động mở khóa ví nếu trước đó bị khóa do nhập sai PIN
        wallet.ResetFailedPinAttempts();
        if (wallet.Status == WalletStatus.Locked)
        {
            wallet.Unlock();
            _logger.LogInformation("Ví của người dùng {UserId} đã được tự động mở khóa sau khi xác thực OTP thành công.", request.UserId);
        }

        // 4. Cập nhật mã PIN trên thực thể Wallet
        if (wallet.HasPin)
        {
            wallet.ChangePin(hashedNewPin);
        }
        else
        {
            wallet.SetPin(hashedNewPin);
        }

        await _walletRepository.UpdateAsync(wallet, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Người dùng {UserId} đã đặt lại mã PIN ví thành công qua mã xác thực OTP.", request.UserId);

        return true;
    }
}
