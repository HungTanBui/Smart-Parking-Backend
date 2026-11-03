using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayReturn;

/// <summary>
/// Command to process customer browser redirect return from VNPAY.
/// </summary>
public record ProcessVnpayReturnCommand(IDictionary<string, string> QueryParameters) : IRequest<PaymentTransactionDto?>;

/// <summary>
/// Handler for processing VNPAY return redirect.
/// </summary>
public class ProcessVnpayReturnHandler : IRequestHandler<ProcessVnpayReturnCommand, PaymentTransactionDto?>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IVnpayService _vnpayService;
    private readonly ILogger<ProcessVnpayReturnHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the ProcessVnpayReturnHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="vnpayService">The VNPAY gateway service.</param>
    /// <param name="logger">The logger.</param>
    public ProcessVnpayReturnHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IVnpayService vnpayService,
        ILogger<ProcessVnpayReturnHandler> logger)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _vnpayService = vnpayService;
        _logger = logger;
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
            }
            else
            {
                transaction.MarkAsFailed(
                    reason: validation.ErrorMessage ?? "Payment failed",
                    responseCode: validation.ResponseCode);
            }

            _paymentRepository.Update(transaction);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return PaymentTransactionDto.FromEntity(transaction);
    }
}

