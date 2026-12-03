using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Common;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.WithdrawWallet;

/// <summary>
/// Xử lý yêu cầu rút tiền từ ví về tài khoản ngân hàng (xác thực mã PIN bảo mật).
/// </summary>
public class WithdrawWalletCommandHandler : IRequestHandler<WithdrawWalletCommand, WithdrawWalletResponseDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPinHasher _pinHasher;
    private readonly ILogger<WithdrawWalletCommandHandler> _logger;

    public WithdrawWalletCommandHandler(
        IWalletRepository walletRepository,
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IPinHasher pinHasher,
        ILogger<WithdrawWalletCommandHandler> logger)
    {
        _walletRepository = walletRepository;
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _pinHasher = pinHasher;
        _logger = logger;
    }

    /// <summary>
    /// Processes a wallet withdrawal to the specified bank account after verifying the user's PIN and balance.
    /// </summary>
    /// <param name="request">The command containing the withdrawal amount, bank account details, PIN, and optional note.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The completed withdrawal details and remaining wallet balance.</returns>
    public async Task<WithdrawWalletResponseDto> Handle(WithdrawWalletCommand request, CancellationToken cancellationToken)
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

        var isPinValid = _pinHasher.VerifyPin(request.Pin, wallet.PinHash!);
        if (!isPinValid)
        {
            wallet.RecordFailedPinAttempt();
            await _walletRepository.UpdateAsync(wallet, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var remainingAttempts = Math.Max(0, 5 - wallet.FailedPinAttempts);
            var errorMsg = wallet.Status == WalletStatus.Locked
                ? PaymentMessages.WalletLocked
                : $"Mã PIN không chính xác. Bạn còn {remainingAttempts} lần thử.";

            throw new BadRequestException(errorMsg, ErrorCodes.CODE_INVALID_WALLET_PIN);
        }

        wallet.ResetFailedPinAttempts();

        if (wallet.Balance < request.Amount)
        {
            throw new BadRequestException(
                $"Số dư ví không đủ ({wallet.Balance:N0} VND) để rút {request.Amount:N0} VND.",
                ErrorCodes.CODE_INSUFFICIENT_WALLET_BALANCE);
        }

        var balanceBefore = wallet.Balance;
        var maskedAccountNumber = PiiMasker.MaskBankAccountNumber(request.BankAccountNumber) ?? string.Empty;
        var description = string.IsNullOrWhiteSpace(request.Note)
            ? $"Rút tiền về tài khoản ngân hàng {request.BankName} ({maskedAccountNumber} - {request.BankAccountHolder})"
            : request.Note.Trim();

        wallet.Withdraw(request.Amount);
        await _walletRepository.UpdateAsync(wallet, cancellationToken);

        var txnRef = "WITHDRAW_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "_" + Random.Shared.Next(1000, 9999);
        var walletTx = WalletTransaction.CreateWithdraw(
            walletId: wallet.Id,
            userId: request.UserId,
            amount: request.Amount,
            balanceBefore: balanceBefore,
            bankName: request.BankName,
            bankAccountNumber: request.BankAccountNumber,
            bankAccountHolder: request.BankAccountHolder,
            description: description,
            referenceId: txnRef);

        await _walletRepository.AddTransactionAsync(walletTx, cancellationToken);

        var paymentTx = PaymentTransaction.Create(
            transactionReference: txnRef,
            amount: request.Amount,
            orderInfo: description,
            paymentMethod: PaymentMethod.Wallet,
            paymentType: PaymentType.Other,
            orderReferenceId: wallet.Id.ToString(),
            userId: request.UserId);

        paymentTx.MarkAsCompleted(
            vnpayTransactionNo: txnRef,
            bankCode: request.BankName,
            bankTranNo: request.BankAccountNumber,
            cardType: "BANK_TRANSFER",
            responseCode: "00",
            payDate: DateTime.UtcNow);

        await _paymentRepository.AddAsync(paymentTx, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Người dùng {UserId} rút thành công {Amount} VND về ngân hàng {BankName} ({AccountNumber}). Số dư còn lại: {RemainingBalance}",
            request.UserId, request.Amount, request.BankName, maskedAccountNumber, wallet.Balance);

        return new WithdrawWalletResponseDto(
            TransactionId: walletTx.Id,
            Amount: request.Amount,
            RemainingBalance: wallet.Balance,
            BankName: request.BankName,
            BankAccountNumber: maskedAccountNumber,
            BankAccountHolder: request.BankAccountHolder,
            Status: "Completed",
            CreatedAt: walletTx.CreatedAt);
    }
}
