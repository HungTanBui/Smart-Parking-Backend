using MediatR;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;

/// <summary>
/// Handler for CreateVnpayPaymentUrlCommand.
/// </summary>
public class CreateVnpayPaymentUrlHandler : IRequestHandler<CreateVnpayPaymentUrlCommand, CreatePaymentUrlResponseDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IVnpayService _vnpayService;

    /// <summary>
    /// Initializes a new instance of the CreateVnpayPaymentUrlHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="vnpayService">The VNPAY gateway service.</param>
    public CreateVnpayPaymentUrlHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IVnpayService vnpayService)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _vnpayService = vnpayService;
    }

    /// <summary>
    /// Handles creation of transaction record and generates gateway URL.
    /// </summary>
    /// <param name="request">The command parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Response containing payment URL and transaction reference.</returns>
    public async Task<CreatePaymentUrlResponseDto> Handle(
        CreateVnpayPaymentUrlCommand request,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var txnRef = $"{now:yyMMddHHmmss}_{Random.Shared.Next(1000, 9999)}";
        var clientIp = string.IsNullOrWhiteSpace(request.IpAddress) ? "127.0.0.1" : request.IpAddress;

        var transaction = PaymentTransaction.Create(
            transactionReference: txnRef,
            amount: request.Amount,
            orderInfo: request.OrderInfo,
            paymentMethod: PaymentMethod.Vnpay,
            paymentType: request.PaymentType,
            orderReferenceId: request.OrderReferenceId,
            userId: request.UserId);

        await _paymentRepository.AddAsync(transaction, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var vnpayRequest = new VnpayPaymentRequest(
            TransactionReference: txnRef,
            Amount: request.Amount,
            OrderInfo: request.OrderInfo,
            IpAddress: clientIp,
            CreatedDate: now,
            ReturnUrl: request.ReturnUrl);

        var paymentUrl = _vnpayService.CreatePaymentUrl(vnpayRequest);

        return new CreatePaymentUrlResponseDto(
            PaymentId: transaction.Id,
            TransactionReference: txnRef,
            PaymentUrl: paymentUrl,
            Amount: request.Amount,
            OrderInfo: request.OrderInfo);
    }
}

