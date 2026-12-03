using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;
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
    private readonly IPaymentCompletionService _completionService;
    private readonly INotificationSender? _notificationSender;
    private readonly ILogger<ProcessVnpayReturnHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the ProcessVnpayReturnHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="vnpayService">The VNPAY gateway service.</param>
    /// <param name="completionService">Shared completion logic (status, wallet credit, receipt).</param>
    /// <param name="logger">The logger.</param>
    /// <param name="notificationSender">Optional notification sender for post-completion alerts.</param>
    public ProcessVnpayReturnHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IVnpayService vnpayService,
        IPaymentCompletionService completionService,
        ILogger<ProcessVnpayReturnHandler> logger,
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
    /// Handles the customer return redirect from VNPAY. Writes state only for a valid checksum and matching amount.
    /// </summary>
    /// <param name="request">The return query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The transaction DTO if found, or null if the checksum or amount is invalid.</returns>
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

        // Same guard as the IPN: a signed callback for a different amount must not complete the order.
        if (transaction.Amount != validation.Amount)
        {
            _logger.LogWarning(
                "VNPAY Return amount mismatch for TxnRef {TxnRef}: Expected {Expected}, Received {Received}",
                validation.TransactionReference, transaction.Amount, validation.Amount);
            return null;
        }

        if (transaction.Status == PaymentStatus.Pending || transaction.Status == PaymentStatus.Processing)
        {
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
            }
            else
            {
                transaction.MarkAsFailed(
                    reason: validation.ErrorMessage ?? "Payment failed",
                    responseCode: validation.ResponseCode);

                _paymentRepository.Update(transaction);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }

        return PaymentTransactionDto.FromEntity(transaction);
    }
}
