using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;

/// <summary>
/// Xử lý yêu cầu nạp tiền vào ví người dùng.
/// </summary>
public class TopupWalletCommandHandler : IRequestHandler<TopupWalletCommand, TopupWalletResponseDto>
{
    private readonly IWalletRepository _walletRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IVnpayService _vnpayService;
    private readonly IPayosService _payosService;
    private readonly ILogger<TopupWalletCommandHandler> _logger;

    public TopupWalletCommandHandler(
        IWalletRepository walletRepository,
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IVnpayService vnpayService,
        IPayosService payosService,
        ILogger<TopupWalletCommandHandler> logger)
    {
        _walletRepository = walletRepository;
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _vnpayService = vnpayService;
        _payosService = payosService;
        _logger = logger;
    }

    /// <summary>
    /// Returns true when the caller may use the payment method. Direct credits the wallet without any payment,
    /// so only administrators may use it.
    /// </summary>
    /// <param name="paymentMethod">Requested method.</param>
    /// <param name="isAdmin">True when the caller is an administrator.</param>
    /// <returns>True when allowed.</returns>
    public static bool IsMethodAllowed(string? paymentMethod, bool isAdmin)
    {
        if (string.IsNullOrWhiteSpace(paymentMethod))
        {
            return false;
        }

        return paymentMethod.Equals("Vnpay", StringComparison.OrdinalIgnoreCase) ||
               paymentMethod.Equals("Payos", StringComparison.OrdinalIgnoreCase) ||
               (isAdmin && paymentMethod.Equals("Direct", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Handles a wallet top-up: Direct (admin only) credits immediately, VNPAY/PayOS create a pending gateway payment.
    /// </summary>
    /// <param name="request">The top-up command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The top-up result.</returns>
    public async Task<TopupWalletResponseDto> Handle(TopupWalletCommand request, CancellationToken cancellationToken)
    {
        // Re-checked here so a missing validator registration can never let users mint balance.
        if (!IsMethodAllowed(request.PaymentMethod, request.IsAdmin))
        {
            throw new BadRequestException(PaymentMessages.TopupMethodNotAllowed, ErrorCodes.CODE_TOPUP_METHOD_NOT_ALLOWED);
        }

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

        var description = string.IsNullOrWhiteSpace(request.Description) || request.Description.Contains("SmartParking")
            ? (request.PaymentMethod.Equals("Payos", StringComparison.OrdinalIgnoreCase)
                ? "Nạp tiền từ ngân hàng qua chuyển khoản VietQR"
                : request.PaymentMethod.Equals("Vnpay", StringComparison.OrdinalIgnoreCase)
                    ? "Nạp tiền từ tài khoản ngân hàng qua VNPAY"
                    : "Nạp tiền từ ngân hàng liên kết vào ví")
            : request.Description.Trim();

        // 1. Nạp tiền trực tiếp (Direct Top-up)
        if (request.PaymentMethod.Equals("Direct", StringComparison.OrdinalIgnoreCase))
        {
            var balanceBefore = wallet.Balance;
            wallet.Deposit(request.Amount, description);
            await _walletRepository.UpdateAsync(wallet, cancellationToken);

            var txnRef = "TOPUP_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "_" + Random.Shared.Next(1000, 9999);
            var walletTx = WalletTransaction.CreateTopup(
                walletId: wallet.Id,
                userId: request.UserId,
                amount: request.Amount,
                balanceBefore: balanceBefore,
                description: description,
                referenceId: txnRef);

            await _walletRepository.AddTransactionAsync(walletTx, cancellationToken);

            var paymentTx = PaymentTransaction.Create(
                transactionReference: txnRef,
                amount: request.Amount,
                orderInfo: description,
                paymentMethod: PaymentMethod.Wallet,
                paymentType: PaymentType.WalletTopup,
                orderReferenceId: wallet.Id.ToString(),
                userId: request.UserId);

            paymentTx.MarkAsCompleted(
                vnpayTransactionNo: txnRef,
                bankCode: "WALLET",
                bankTranNo: txnRef,
                cardType: "INTERNAL_WALLET",
                responseCode: "00",
                payDate: DateTime.UtcNow);

            await _paymentRepository.AddAsync(paymentTx, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Người dùng {UserId} nạp trực tiếp {Amount} VND vào ví thành công. Số dư mới: {NewBalance}",
                request.UserId, request.Amount, wallet.Balance);

            return new TopupWalletResponseDto(
                TransactionId: walletTx.Id,
                PaymentMethod: "Direct",
                Amount: request.Amount,
                CurrentBalance: wallet.Balance,
                PaymentUrl: null,
                Status: "Completed");
        }

        // 2. Nạp tiền qua cổng VNPAY
        if (request.PaymentMethod.Equals("Vnpay", StringComparison.OrdinalIgnoreCase))
        {
            var txnRef = DateTime.UtcNow.ToString("yyyyMMddHHmmss") + Random.Shared.Next(1000, 9999);
            var paymentTx = PaymentTransaction.Create(
                transactionReference: txnRef,
                amount: request.Amount,
                orderInfo: description,
                paymentMethod: PaymentMethod.Vnpay,
                paymentType: PaymentType.WalletTopup,
                orderReferenceId: wallet.Id.ToString(),
                userId: request.UserId);

            await _paymentRepository.AddAsync(paymentTx, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var vnpayRequest = new VnpayPaymentRequest(
                TransactionReference: txnRef,
                Amount: request.Amount,
                OrderInfo: description,
                IpAddress: request.IpAddress ?? "127.0.0.1",
                CreatedDate: DateTime.UtcNow,
                ReturnUrl: request.ReturnUrl);

            var paymentUrl = _vnpayService.CreatePaymentUrl(vnpayRequest);

            return new TopupWalletResponseDto(
                TransactionId: paymentTx.Id,
                PaymentMethod: "Vnpay",
                Amount: request.Amount,
                CurrentBalance: null,
                PaymentUrl: paymentUrl,
                Status: "Pending");
        }

        // 3. Nạp tiền qua cổng PayOS VietQR
        if (request.PaymentMethod.Equals("Payos", StringComparison.OrdinalIgnoreCase))
        {
            var orderCode = long.Parse(DateTime.UtcNow.ToString("yyMMddHHmmss") + Random.Shared.Next(10, 99));
            var txnRef = orderCode.ToString();

            var paymentTx = PaymentTransaction.Create(
                transactionReference: txnRef,
                amount: request.Amount,
                orderInfo: description,
                paymentMethod: PaymentMethod.PayOs,
                paymentType: PaymentType.WalletTopup,
                orderReferenceId: wallet.Id.ToString(),
                userId: request.UserId);

            await _paymentRepository.AddAsync(paymentTx, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var payosRequest = new CreatePayosLinkRequest(
                OrderCode: orderCode,
                Amount: (int)request.Amount,
                Description: description.Length > 25 ? description[..25] : description,
                ReturnUrl: request.ReturnUrl ?? string.Empty,
                CancelUrl: request.CancelUrl ?? string.Empty);

            var payosResult = await _payosService.CreatePaymentLinkAsync(payosRequest, cancellationToken);

            return new TopupWalletResponseDto(
                TransactionId: paymentTx.Id,
                PaymentMethod: "Payos",
                Amount: request.Amount,
                CurrentBalance: null,
                PaymentUrl: payosResult.CheckoutUrl,
                Status: "Pending");
        }

        throw new BadRequestException(PaymentMessages.PaymentMethodNotSupported, ErrorCodes.CODE_PAYMENT_METHOD_NOT_SUPPORTED);
    }
}
