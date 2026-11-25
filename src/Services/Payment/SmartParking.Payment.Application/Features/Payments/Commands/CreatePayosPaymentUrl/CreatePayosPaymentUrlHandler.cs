using SmartParking.Payment.Application.Common.Services;
using MediatR;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreatePayosPaymentUrl;

/// <summary>
/// Handler for CreatePayosPaymentUrlCommand.
/// </summary>
public class CreatePayosPaymentUrlHandler : IRequestHandler<CreatePayosPaymentUrlCommand, CreatePayosPaymentUrlResponseDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPayosService _payosService;
    private readonly IWalletRepository _walletRepository;
    private readonly IBookingServiceGateway _bookingGateway;

    /// <summary>
    /// Initializes a new instance of CreatePayosPaymentUrlHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="payosService">The PayOS gateway service.</param>
    public CreatePayosPaymentUrlHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IPayosService payosService,
        IWalletRepository walletRepository,
        IBookingServiceGateway bookingGateway)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _payosService = payosService;
        _walletRepository = walletRepository;
        _bookingGateway = bookingGateway;
    }

    /// <summary>
    /// Handles creation of transaction record and generates PayOS checkout URL.
    /// </summary>
    /// <param name="request">The command parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Response containing payment URL, QR code, and order code.</returns>
    public async Task<CreatePayosPaymentUrlResponseDto> Handle(
        CreatePayosPaymentUrlCommand request,
        CancellationToken cancellationToken)
    {
        var lotId = await PaymentLinkGuard.EnsurePayableAsync(_walletRepository, _bookingGateway, _paymentRepository,
            request.PaymentType, request.OrderReferenceId, request.UserId, request.Amount, cancellationToken);

        // PayOS strictly requires a 64-bit positive integer (orderCode <= 9007199254740991).
        // 13-digit Unix ms + 2 random digits produces a 15-digit integer safely within limits.
        var orderCode = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 100 + Random.Shared.Next(10, 99);
        var txnRef = orderCode.ToString();

        var transaction = PaymentTransaction.Create(
            transactionReference: txnRef,
            amount: request.Amount,
            orderInfo: request.OrderInfo,
            paymentMethod: PaymentMethod.PayOs,
            paymentType: request.PaymentType,
            orderReferenceId: request.OrderReferenceId,
            userId: request.UserId,
            lotId: lotId);

        await _paymentRepository.AddAsync(transaction, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var payosRequest = new CreatePayosLinkRequest(
            OrderCode: orderCode,
            Amount: (int)request.Amount,
            Description: request.OrderInfo.Length > 25 ? request.OrderInfo[..25] : request.OrderInfo,
            ReturnUrl: request.ReturnUrl ?? string.Empty,
            CancelUrl: request.CancelUrl ?? string.Empty,
            BuyerName: request.BuyerName,
            BuyerEmail: request.BuyerEmail,
            BuyerPhone: request.BuyerPhone);

        var payosResult = await _payosService.CreatePaymentLinkAsync(payosRequest, cancellationToken);

        return new CreatePayosPaymentUrlResponseDto(
            PaymentId: transaction.Id,
            OrderCode: orderCode,
            TransactionReference: txnRef,
            PaymentUrl: payosResult.CheckoutUrl,
            QrCode: payosResult.QrCode,
            Amount: request.Amount,
            OrderInfo: request.OrderInfo,
            PaymentLinkId: payosResult.PaymentLinkId);
    }
}

