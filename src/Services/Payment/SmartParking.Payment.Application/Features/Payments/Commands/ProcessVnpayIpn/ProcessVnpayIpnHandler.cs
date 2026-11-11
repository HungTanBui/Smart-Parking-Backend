using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;

/// <summary>
/// Handler for processing VNPAY Instant Payment Notification (IPN) callbacks.
/// </summary>
public class ProcessVnpayIpnHandler : IRequestHandler<ProcessVnpayIpnCommand, VnpayIpnResponseDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IVnpayService _vnpayService;
    private readonly ILogger<ProcessVnpayIpnHandler> _logger;
    private readonly IWalletRepository? _walletRepository;
    private readonly ISender? _sender;

    public ProcessVnpayIpnHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IVnpayService vnpayService,
        ILogger<ProcessVnpayIpnHandler> logger,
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

    public async Task<VnpayIpnResponseDto> Handle(ProcessVnpayIpnCommand request, CancellationToken cancellationToken)
    {
        var validation = _vnpayService.ValidateCallback(request.QueryParameters);

        if (!validation.IsValidSignature)
        {
            _logger.LogWarning("VNPAY IPN signature validation failed.");
            return new VnpayIpnResponseDto("97", "Invalid Checksum");
        }

        var transaction = await _paymentRepository.GetByReferenceAsync(validation.TransactionReference, cancellationToken);
        if (transaction == null)
        {
            _logger.LogWarning("VNPAY IPN order not found: TxnRef {TxnRef}", validation.TransactionReference);
            return new VnpayIpnResponseDto("01", "Order Not Found");
        }

        if (transaction.Amount != validation.Amount)
        {
            _logger.LogWarning(
                "VNPAY IPN amount mismatch for TxnRef {TxnRef}: Expected {Expected}, Received {Received}",
                validation.TransactionReference, transaction.Amount, validation.Amount);
            return new VnpayIpnResponseDto("04", "Invalid Amount");
        }

        if (transaction.Status == PaymentStatus.Completed || transaction.Status == PaymentStatus.Failed)
        {
            _logger.LogInformation("VNPAY IPN order already confirmed: TxnRef {TxnRef}, Status {Status}", validation.TransactionReference, transaction.Status);
            return new VnpayIpnResponseDto("02", "Order already confirmed");
        }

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

            _logger.LogInformation("VNPAY IPN payment succeeded: TxnRef {TxnRef}, Amount {Amount}", validation.TransactionReference, validation.Amount);
        }
        else
        {
            transaction.MarkAsFailed(
                reason: $"Thanh toán thất bại từ VNPAY (Mã lỗi: {validation.ResponseCode})",
                responseCode: validation.ResponseCode);

            _logger.LogWarning("VNPAY IPN payment failed: TxnRef {TxnRef}, ResponseCode {Code}", validation.TransactionReference, validation.ResponseCode);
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
                _logger.LogWarning(ex, "Failed to auto-issue receipt on VNPAY IPN for Payment {PaymentId}", transaction.Id);
            }
        }
        return new VnpayIpnResponseDto("00", "Confirm Success");
    }
}
