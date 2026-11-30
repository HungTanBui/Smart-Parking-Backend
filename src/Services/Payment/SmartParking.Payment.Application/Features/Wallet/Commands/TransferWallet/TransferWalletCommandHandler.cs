using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.TransferWallet;

/// <summary>
/// Xử lý giao dịch chuyển tiền trực tiếp giữa 2 ví trong hệ thống (bảo mật bằng mã PIN, hỗ trợ UserId hoặc Số điện thoại).
/// </summary>
public class TransferWalletCommandHandler : IRequestHandler<TransferWalletCommand, TransferWalletResponseDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPinHasher _pinHasher;
    private readonly ILogger<TransferWalletCommandHandler> _logger;
    private readonly IUserContactGateway? _userContactGateway;

    public TransferWalletCommandHandler(
        IWalletRepository walletRepository,
        IUnitOfWork unitOfWork,
        IPinHasher pinHasher,
        ILogger<TransferWalletCommandHandler> logger,
        IUserContactGateway? userContactGateway = null)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
        _pinHasher = pinHasher;
        _logger = logger;
        _userContactGateway = userContactGateway;
    }

    /// <summary>
    /// Transfers funds from the sender's wallet to the recipient's wallet after verifying PIN, daily limits, and balance.
    /// </summary>
    /// <param name="request">The command containing sender, recipient, transfer amount, PIN, and optional note.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The completed transfer summary and updated sender balance.</returns>
    public async Task<TransferWalletResponseDto> Handle(TransferWalletCommand request, CancellationToken cancellationToken)
    {
        // 1. Xác định UserId của người nhận (từ ReceiverUserId hoặc tra cứu qua ReceiverPhone)
        Guid targetReceiverUserId;
        if (request.ReceiverUserId.HasValue && request.ReceiverUserId.Value != Guid.Empty)
        {
            targetReceiverUserId = request.ReceiverUserId.Value;
        }
        else if (!string.IsNullOrWhiteSpace(request.ReceiverPhone))
        {
            if (_userContactGateway == null)
            {
                throw new InvalidOperationException("UserContactGateway chưa được cấu hình để tra cứu theo SĐT.");
            }

            var contact = await _userContactGateway.GetUserByPhoneAsync(request.ReceiverPhone.Trim(), cancellationToken);
            if (contact == null)
            {
                throw new NotFoundException(PaymentMessages.RecipientNotFound, ErrorCodes.CODE_RECIPIENT_NOT_FOUND);
            }
            targetReceiverUserId = contact.UserId;
        }
        else
        {
            throw new BadRequestException(PaymentMessages.ReceiverPhoneOrIdRequired);
        }

        if (request.SenderUserId == targetReceiverUserId)
        {
            throw new BadRequestException(PaymentMessages.CannotTransferToSelf, ErrorCodes.CODE_CANNOT_TRANSFER_TO_SELF);
        }

        // 2. Kiểm tra ví người gửi
        var senderWallet = await _walletRepository.GetByUserIdAsync(request.SenderUserId, cancellationToken);
        if (senderWallet == null)
        {
            throw new NotFoundException(PaymentMessages.WalletNotFound, ErrorCodes.CODE_WALLET_NOT_FOUND);
        }

        if (senderWallet.Status != WalletStatus.Active)
        {
            throw new BadRequestException(PaymentMessages.WalletLocked, ErrorCodes.CODE_WALLET_LOCKED);
        }

        if (!senderWallet.HasPin)
        {
            throw new BadRequestException(PaymentMessages.WalletPinNotSet, ErrorCodes.CODE_WALLET_PIN_NOT_SET);
        }

        // 3. Xác thực mã PIN người gửi
        var isPinValid = _pinHasher.VerifyPin(request.Pin, senderWallet.PinHash!);
        if (!isPinValid)
        {
            senderWallet.RecordFailedPinAttempt();
            await _walletRepository.UpdateAsync(senderWallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var remainingAttempts = Math.Max(0, 5 - senderWallet.FailedPinAttempts);
            var errorMsg = senderWallet.Status == WalletStatus.Locked
                ? PaymentMessages.WalletLocked
                : $"Mã PIN không chính xác. Bạn còn {remainingAttempts} lần thử.";

            throw new BadRequestException(errorMsg, ErrorCodes.CODE_INVALID_WALLET_PIN);
        }

        senderWallet.ResetFailedPinAttempts();

        // 4. Kiểm tra hạn mức chi tiêu trong ngày
        var todaySpent = await _walletRepository.GetDailySpentAmountAsync(senderWallet.Id, DateTime.UtcNow.Date, cancellationToken);
        if (senderWallet.DailySpendingLimit > 0 && todaySpent + request.Amount > senderWallet.DailySpendingLimit)
        {
            throw new BadRequestException(
                string.Format(PaymentMessages.DailySpendingLimitExceeded, senderWallet.DailySpendingLimit, todaySpent),
                ErrorCodes.CODE_DAILY_SPENDING_LIMIT_EXCEEDED);
        }

        // 5. Kiểm tra số dư người gửi
        if (senderWallet.Balance < request.Amount)
        {
            throw new BadRequestException(
                $"Số dư ví không đủ ({senderWallet.Balance:N0} VND) để chuyển số tiền {request.Amount:N0} VND.",
                ErrorCodes.CODE_INSUFFICIENT_WALLET_BALANCE);
        }

        // 6. Lấy hoặc khởi tạo ví người nhận
        var receiverWallet = await _walletRepository.GetByUserIdAsync(targetReceiverUserId, cancellationToken);
        if (receiverWallet == null)
        {
            receiverWallet = Domain.Entities.Wallet.Create(targetReceiverUserId, 0m);
            await _walletRepository.AddAsync(receiverWallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        if (receiverWallet.Status != WalletStatus.Active)
        {
            throw new BadRequestException(PaymentMessages.ReceiverWalletLocked, ErrorCodes.CODE_RECEIVER_WALLET_LOCKED);
        }

        // 7. Tra cứu thông tin hiển thị người nhận và người gửi
        string receiverDisplayName = "bạn bè";
        if (_userContactGateway != null)
        {
            try
            {
                var receiverContact = await _userContactGateway.GetUserContactAsync(targetReceiverUserId, cancellationToken);
                if (receiverContact != null && !string.IsNullOrWhiteSpace(receiverContact.FullName))
                {
                    receiverDisplayName = receiverContact.FullName;
                }
                else if (receiverContact != null && !string.IsNullOrWhiteSpace(receiverContact.PhoneNumber))
                {
                    receiverDisplayName = receiverContact.PhoneNumber;
                }
                else if (!string.IsNullOrWhiteSpace(request.ReceiverPhone))
                {
                    receiverDisplayName = request.ReceiverPhone.Trim();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không thể tra cứu thông tin người nhận {ReceiverUserId}", targetReceiverUserId);
                if (!string.IsNullOrWhiteSpace(request.ReceiverPhone)) receiverDisplayName = request.ReceiverPhone.Trim();
            }
        }
        else if (!string.IsNullOrWhiteSpace(request.ReceiverPhone))
        {
            receiverDisplayName = request.ReceiverPhone.Trim();
        }

        string senderDisplayName = "người dùng SPACEIN";
        if (_userContactGateway != null)
        {
            try
            {
                var senderContact = await _userContactGateway.GetUserContactAsync(request.SenderUserId, cancellationToken);
                if (senderContact != null && !string.IsNullOrWhiteSpace(senderContact.FullName))
                {
                    senderDisplayName = senderContact.FullName;
                }
                else if (senderContact != null && !string.IsNullOrWhiteSpace(senderContact.PhoneNumber))
                {
                    senderDisplayName = senderContact.PhoneNumber;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không thể tra cứu thông tin người gửi {SenderUserId}", request.SenderUserId);
            }
        }

        var senderBalanceBefore = senderWallet.Balance;
        var receiverBalanceBefore = receiverWallet.Balance;

        var noteSuffix = !string.IsNullOrWhiteSpace(request.Note) ? $": {request.Note.Trim()}" : "";
        var senderDescription = $"Chuyển tiền đến {receiverDisplayName}{noteSuffix}";
        var receiverDescription = $"Nhận tiền từ {senderDisplayName}{noteSuffix}";

        senderWallet.Deduct(request.Amount);
        receiverWallet.Deposit(request.Amount);

        var txnRef = "TRANSFER_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "_" + Random.Shared.Next(1000, 9999);

        // 8. Ghi nhận lịch sử giao dịch cho cả 2 bên
        var senderTx = WalletTransaction.CreateTransferOut(
            walletId: senderWallet.Id,
            userId: request.SenderUserId,
            amount: request.Amount,
            balanceBefore: senderBalanceBefore,
            receiverUserId: targetReceiverUserId,
            description: senderDescription,
            referenceId: txnRef);

        var receiverTx = WalletTransaction.CreateTransferIn(
            walletId: receiverWallet.Id,
            userId: targetReceiverUserId,
            amount: request.Amount,
            balanceBefore: receiverBalanceBefore,
            senderUserId: request.SenderUserId,
            description: receiverDescription,
            referenceId: txnRef);

        await _walletRepository.AddTransactionAsync(senderTx, cancellationToken);
        await _walletRepository.AddTransactionAsync(receiverTx, cancellationToken);

        await _walletRepository.UpdateAsync(senderWallet, cancellationToken);
        await _walletRepository.UpdateAsync(receiverWallet, cancellationToken);

        // 9. Lưu toàn bộ thay đổi
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var isLowBalance = senderWallet.IsLowBalance;
        var lowBalanceAlert = isLowBalance
            ? string.Format(PaymentMessages.LowBalanceAlertFormat, senderWallet.Balance, senderWallet.LowBalanceAlertThreshold)
            : null;

        _logger.LogInformation(
            "Người dùng {SenderUserId} đã chuyển thành công {Amount} VND tới {ReceiverUserId}. Mã tham chiếu: {Ref}",
            request.SenderUserId, request.Amount, targetReceiverUserId, txnRef);

        return new TransferWalletResponseDto(
            TransactionId: senderTx.Id,
            ReceiverUserId: targetReceiverUserId,
            Amount: request.Amount,
            RemainingBalance: senderWallet.Balance,
            Status: "Completed",
            CreatedAt: DateTime.UtcNow,
            IsLowBalance: isLowBalance,
            LowBalanceAlert: lowBalanceAlert);
    }
}
