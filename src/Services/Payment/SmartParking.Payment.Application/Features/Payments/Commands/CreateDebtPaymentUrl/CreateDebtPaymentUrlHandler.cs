using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreateDebtPaymentUrl;

/// <summary>
/// Handler for CreateDebtPaymentUrlCommand.
/// </summary>
public class CreateDebtPaymentUrlHandler : IRequestHandler<CreateDebtPaymentUrlCommand, CreateDebtPaymentUrlResponseDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPayosService _payosService;
    private readonly IVnpayService _vnpayService;
    private readonly ILogger<CreateDebtPaymentUrlHandler> _logger;

    public CreateDebtPaymentUrlHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IPayosService payosService,
        IVnpayService vnpayService,
        ILogger<CreateDebtPaymentUrlHandler> logger)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _payosService = payosService;
        _vnpayService = vnpayService;
        _logger = logger;
    }

    public async Task<CreateDebtPaymentUrlResponseDto> Handle(
        CreateDebtPaymentUrlCommand request,
        CancellationToken cancellationToken)
    {
        var orderInfo = string.IsNullOrWhiteSpace(request.OrderInfo)
            ? $"Thanh toan no phi phien {request.SessionId} - Xe {request.LicensePlate}"
            : request.OrderInfo.Trim();

        if (request.PaymentMethod == PaymentMethod.PayOs)
        {
            var orderCode = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 100 + Random.Shared.Next(10, 99);
            var txnRef = orderCode.ToString();

            var transaction = PaymentTransaction.Create(
                transactionReference: txnRef,
                amount: request.Amount,
                orderInfo: orderInfo,
                paymentMethod: PaymentMethod.PayOs,
                paymentType: PaymentType.DebtSettlement,
                orderReferenceId: request.SessionId,
                userId: request.UserId);

            await _paymentRepository.AddAsync(transaction, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var payosDesc = orderInfo.Length > 25 ? orderInfo[..25] : orderInfo;
            var payosRequest = new CreatePayosLinkRequest(
                OrderCode: orderCode,
                Amount: (int)request.Amount,
                Description: payosDesc,
                ReturnUrl: request.ReturnUrl ?? string.Empty,
                CancelUrl: request.CancelUrl ?? string.Empty);

            var result = await _payosService.CreatePaymentLinkAsync(payosRequest, cancellationToken);

            _logger.LogInformation(
                "Created PayOS debt settlement payment link for Session {SessionId}, OrderCode: {OrderCode}, Amount: {Amount}",
                request.SessionId, orderCode, request.Amount);

            return new CreateDebtPaymentUrlResponseDto(
                PaymentId: transaction.Id,
                TransactionReference: txnRef,
                PaymentUrl: result.CheckoutUrl,
                QrCode: result.QrCode,
                OrderCode: orderCode,
                Amount: request.Amount,
                SessionId: request.SessionId,
                PaymentMethod: PaymentMethod.PayOs);
        }
        else
        {
            var now = DateTime.UtcNow;
            var txnRef = $"{now:yyMMddHHmmss}_{Random.Shared.Next(1000, 9999)}";
            var clientIp = string.IsNullOrWhiteSpace(request.IpAddress) ? "127.0.0.1" : request.IpAddress;

            var transaction = PaymentTransaction.Create(
                transactionReference: txnRef,
                amount: request.Amount,
                orderInfo: orderInfo,
                paymentMethod: PaymentMethod.Vnpay,
                paymentType: PaymentType.DebtSettlement,
                orderReferenceId: request.SessionId,
                userId: request.UserId);

            await _paymentRepository.AddAsync(transaction, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            var vnpayRequest = new VnpayPaymentRequest(
                TransactionReference: txnRef,
                Amount: request.Amount,
                OrderInfo: orderInfo,
                IpAddress: clientIp,
                CreatedDate: now,
                ReturnUrl: request.ReturnUrl);

            var paymentUrl = _vnpayService.CreatePaymentUrl(vnpayRequest);

            _logger.LogInformation(
                "Created VNPay debt settlement payment link for Session {SessionId}, TxnRef: {TxnRef}, Amount: {Amount}",
                request.SessionId, txnRef, request.Amount);

            return new CreateDebtPaymentUrlResponseDto(
                PaymentId: transaction.Id,
                TransactionReference: txnRef,
                PaymentUrl: paymentUrl,
                QrCode: null,
                OrderCode: null,
                Amount: request.Amount,
                SessionId: request.SessionId,
                PaymentMethod: PaymentMethod.Vnpay);
        }
    }
}
