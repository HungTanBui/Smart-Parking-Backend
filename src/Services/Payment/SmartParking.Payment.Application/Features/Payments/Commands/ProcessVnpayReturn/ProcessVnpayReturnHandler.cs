using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayReturn;

/// <summary>
/// Handler for processing VNPAY return redirect.
/// </summary>
public class ProcessVnpayReturnHandler : IRequestHandler<ProcessVnpayReturnCommand, PaymentTransactionDto?>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IVnpayService _vnpayService;
    private readonly ILogger<ProcessVnpayReturnHandler> _logger;
    private readonly IWalletRepository? _walletRepository;
    private readonly ISender? _sender;

    /// <summary>
    /// Initializes a new instance of the ProcessVnpayReturnHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="vnpayService">The VNPAY gateway service.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="walletRepository">The optional wallet repository.</param>
    /// <param name="sender">The optional MediatR sender for auto-issuing receipts.</param>
    public ProcessVnpayReturnHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IVnpayService vnpayService,
        ILogger<ProcessVnpayReturnHandler> logger,
        IWalletRepository? walletRepository = null,
        ISender? sender = null)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _vnpayService = vnpayService;
        _logger = logger;
        _walletRepository = walletRepository;
        _sender = sender;
    }

    /// <summary>
    /// Handles the customer return redirect from VNPAY.
    /// </summary>
    /// <param name="request">The return query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The transaction DTO if found, or null if invalid signature.</returns>
    public async Task<PaymentTransactionDto?> Handle(ProcessVnpayReturnCommand request, CancellationToken cancellationToken)
    {
        var validation = _vnpayService.ValidateCallback(request.QueryParameters);

        if (!validation.IsValidSignature)
        {
            _logger.LogWarning("VNPAY Return signature validation failed for TxnRef {TxnRef}", validation.TransactionReference);
            return null;
        }

        var transaction = await _paymentRepository.GetByReferenceAsync(validation.TransactionReference, cancellationToken);
        if (transaction == null)
        {
            _logger.LogWarning("VNPAY Return order not found: TxnRef {TxnRef}", validation.TransactionReference);
            return null;
        }

        // If transaction is still Pending, synchronize status from return parameters
        if (transaction.Status == PaymentStatus.Pending || transaction.Status == PaymentStatus.Processing)
        {
            if (validation.IsSuccess)
            {
                transaction.MarkAsCompleted(
                    vnpayTransactionNo: validation.VnpayTransactionNo,
                    bankCode: validation.BankCode,
                    bankTranNo: validation.BankTranNo,
                    cardType: validation.CardType,
                    responseCode: validation.ResponseCode,
                    payDate: validation.PayDate);

                // Nạp tiền vào ví nếu giao dịch có loại là WalletTopup
                if (transaction.PaymentType == PaymentType.WalletTopup && transaction.UserId.HasValue && _walletRepository != null)
                {
                    var wallet = await _walletRepository.GetByUserIdAsync(transaction.UserId.Value, cancellationToken);
                    if (wallet != null)
                    {
                        var balanceBefore = wallet.Balance;
                        var bankInfo = !string.IsNullOrWhiteSpace(validation.BankCode) ? $" ({validation.BankCode})" : "";
                        var topupDesc = $"Nạp tiền từ ngân hàng{bankInfo} qua VNPAY";
                        wallet.Deposit(transaction.Amount, topupDesc);
                        await _walletRepository.UpdateAsync(wallet, cancellationToken);

                        var walletTx = WalletTransaction.CreateTopup(
                            walletId: wallet.Id,
                            userId: transaction.UserId.Value,
                            amount: transaction.Amount,
                            balanceBefore: balanceBefore,
                            description: topupDesc,
                            referenceId: validation.TransactionReference);

                        await _walletRepository.AddTransactionAsync(walletTx, cancellationToken);
                    }
                }
            }
            else
            {
                transaction.MarkAsFailed(
                    reason: validation.ErrorMessage ?? "Payment failed",
                    responseCode: validation.ResponseCode);
            }

            _paymentRepository.Update(transaction);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            // Auto-issue receipt & dispatch email on successful payment
            if (_sender != null && validation.IsSuccess)
            {
                try
                {
                    await _sender.Send(new CreateReceiptCommand(
                        PaymentId: transaction.Id,
                        PayerName: validation.BankCode ?? "Khách hàng",
                        ActorId: transaction.UserId,
                        ActorEmail: null), cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to auto-issue receipt on VNPAY return for Payment {PaymentId}", transaction.Id);
                }
            }
        }

        return PaymentTransactionDto.FromEntity(transaction);
    }
}
