using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPayosPaymentByOrderCode;

/// <summary>
/// Handler for GetPayosPaymentByOrderCodeQuery.
/// </summary>
public class GetPayosPaymentByOrderCodeHandler : IRequestHandler<GetPayosPaymentByOrderCodeQuery, PaymentTransactionDto?>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPayosService _payosService;
    private readonly ILogger<GetPayosPaymentByOrderCodeHandler> _logger;
    private readonly ISender? _sender;

    /// <summary>
    /// Initializes a new instance of GetPayosPaymentByOrderCodeHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="unitOfWork">The unit of work.</param>
    /// <param name="payosService">The PayOS gateway service.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="sender">The optional MediatR sender for auto-issuing receipts.</param>
    public GetPayosPaymentByOrderCodeHandler(
        IPaymentRepository paymentRepository,
        IUnitOfWork unitOfWork,
        IPayosService payosService,
        ILogger<GetPayosPaymentByOrderCodeHandler> logger,
        ISender? sender = null)
    {
        _paymentRepository = paymentRepository;
        _unitOfWork = unitOfWork;
        _payosService = payosService;
        _logger = logger;
        _sender = sender;
    }

    /// <summary>
    /// Handles querying and synchronizing PayOS transaction status.
    /// </summary>
    /// <param name="request">Query containing OrderCode.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transaction DTO if found, otherwise null.</returns>
    public async Task<PaymentTransactionDto?> Handle(
        GetPayosPaymentByOrderCodeQuery request,
        CancellationToken cancellationToken)
    {
        var txnRef = request.OrderCode.ToString();
        var transaction = await _paymentRepository.GetByReferenceAsync(txnRef, cancellationToken);

        if (transaction == null)
        {
            _logger.LogWarning("No payment transaction found with PayOS orderCode reference {TxnRef}", txnRef);
            return null;
        }

        // If transaction is still Pending or Processing, poll PayOS API to reconcile status immediately
        if (transaction.Status == PaymentStatus.Pending || transaction.Status == PaymentStatus.Processing)
        {
            try
            {
                var payosInfo = await _payosService.GetPaymentLinkInformationAsync(request.OrderCode, cancellationToken);
                if (string.Equals(payosInfo.Status, "PAID", StringComparison.OrdinalIgnoreCase))
                {
                    transaction.MarkAsCompleted(
                        vnpayTransactionNo: payosInfo.Id,
                        bankCode: "VietQR",
                        bankTranNo: payosInfo.OrderCode.ToString(),
                        cardType: "VietQR",
                        responseCode: "00",
                        payDate: DateTime.UtcNow);

                    await _unitOfWork.SaveChangesAsync(cancellationToken);
                    _logger.LogInformation("Payment {Id} for orderCode {OrderCode} updated to Completed via PayOS status sync.", transaction.Id, request.OrderCode);

                    // Auto-issue receipt & dispatch email on successful PayOS payment
                    if (_sender != null)
                    {
                        try
                        {
                            await _sender.Send(new CreateReceiptCommand(
                                PaymentId: transaction.Id,
                                PayerName: "Khách hàng",
                                ActorId: transaction.UserId,
                                ActorEmail: null), cancellationToken);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "Failed to auto-issue receipt on PayOS status sync for Payment {PaymentId}", transaction.Id);
                        }
                    }
                }
                else if (string.Equals(payosInfo.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase))
                {
                    transaction.MarkAsCancelled(payosInfo.CancellationReason ?? "Người dùng hủy thanh toán PayOS");
                    await _unitOfWork.SaveChangesAsync(cancellationToken);
                    _logger.LogInformation("Payment {Id} for orderCode {OrderCode} updated to Cancelled via PayOS status sync.", transaction.Id, request.OrderCode);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to synchronize status from PayOS for orderCode {OrderCode}. Returning local state.", request.OrderCode);
            }
        }

        return PaymentTransactionDto.FromEntity(transaction);
    }
}

