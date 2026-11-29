using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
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
    private readonly IPaymentCompletionService _completionService;
    private readonly INotificationSender? _notificationSender;
    private readonly ILogger<ProcessVnpayIpnHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the ProcessVnpayIpnHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="vnpayService">The VNPAY gateway service.</param>
    /// <param name="completionService">Shared completion logic (status, wallet credit, receipt).</param>
    /// <param name="logger">The logger.</param>
    /// <param name="notificationSender">Optional notification sender for post-completion alerts.</param>
    public ProcessVnpayIpnHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IVnpayService vnpayService,
        IPaymentCompletionService completionService,
        ILogger<ProcessVnpayIpnHandler> logger,
        INotificationSender? notificationSender = null)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _vnpayService = vnpayService;
        _completionService = completionService;
        _logger = logger;
        _notificationSender = notificationSender;
    }

    /// <summary>
    /// Handles a VNPAY IPN: verifies the checksum, amount and state, then completes or fails the transaction.
    /// </summary>
    /// <param name="request">The IPN query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The VNPAY acknowledgement code.</returns>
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
            var completed = await _completionService.CompleteAsync(
                transaction,
                VnpayCompletion.FromCallback(validation),
                cancellationToken);

            if (completed)
            {
                await VnpayCompletion.NotifyCompletedAsync(_notificationSender, transaction, _logger, cancellationToken);
            }

            _logger.LogInformation("VNPAY IPN payment succeeded: TxnRef {TxnRef}, Amount {Amount}", validation.TransactionReference, validation.Amount);
            return new VnpayIpnResponseDto("00", "Confirm Success");
        }

        transaction.MarkAsFailed(
            reason: $"Thanh toán thất bại từ VNPAY (Mã lỗi: {validation.ResponseCode})",
            responseCode: validation.ResponseCode);

        _logger.LogWarning("VNPAY IPN payment failed: TxnRef {TxnRef}, ResponseCode {Code}", validation.TransactionReference, validation.ResponseCode);

        _paymentRepository.Update(transaction);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return new VnpayIpnResponseDto("00", "Confirm Success");
    }
}
