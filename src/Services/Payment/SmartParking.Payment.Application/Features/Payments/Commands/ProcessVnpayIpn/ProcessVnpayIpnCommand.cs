using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;

/// <summary>
/// Command to process an asynchronous Server-to-Server Instant Payment Notification (IPN) webhook from VNPAY.
/// </summary>
public record ProcessVnpayIpnCommand(IDictionary<string, string> QueryParameters) : IRequest<VnpayIpnResponseDto>;

/// <summary>
/// Handler for processing VNPAY IPN webhook requests with signature validation and idempotency protection.
/// </summary>
public class ProcessVnpayIpnHandler : IRequestHandler<ProcessVnpayIpnCommand, VnpayIpnResponseDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IVnpayService _vnpayService;
    private readonly ILogger<ProcessVnpayIpnHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the ProcessVnpayIpnHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="vnpayService">The VNPAY gateway service.</param>
    /// <param name="logger">The logger.</param>
    public ProcessVnpayIpnHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IVnpayService vnpayService,
        ILogger<ProcessVnpayIpnHandler> logger)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _vnpayService = vnpayService;
        _logger = logger;
    }

    /// <summary>
    /// Handles the IPN webhook request from VNPAY.
    /// </summary>
    /// <param name="request">The IPN query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Standard VNPAY IPN JSON response code and message.</returns>
    public async Task<VnpayIpnResponseDto> Handle(ProcessVnpayIpnCommand request, CancellationToken cancellationToken)
    {
        var validation = _vnpayService.ValidateCallback(request.QueryParameters);

        if (!validation.IsValidSignature)
        {
            _logger.LogWarning("VNPAY IPN validation failed: Invalid signature for TxnRef {TxnRef}", validation.TransactionReference);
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

            _logger.LogInformation("VNPAY IPN payment succeeded: TxnRef {TxnRef}, Amount {Amount}", validation.TransactionReference, validation.Amount);
        }
        else
        {
            transaction.MarkAsFailed(
                reason: validation.ErrorMessage ?? "Payment failed",
                responseCode: validation.ResponseCode);

            _logger.LogWarning("VNPAY IPN payment failed: TxnRef {TxnRef}, Code {Code}, Reason {Reason}",
                validation.TransactionReference, validation.ResponseCode, validation.ErrorMessage);
        }

        _paymentRepository.Update(transaction);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new VnpayIpnResponseDto("00", "Confirm Success");
    }
}

