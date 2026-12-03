using MediatR;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptByPaymentId;

/// <summary>
/// Pure Read-Only query handler for retrieving payment receipt metadata.
/// Complies with strict CQRS: no database mutations or side-effects.
/// </summary>
public class GetReceiptByPaymentIdHandler : IRequestHandler<GetReceiptByPaymentIdQuery, PaymentReceiptDto>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IReceiptRepository _receiptRepository;

    public GetReceiptByPaymentIdHandler(
        IPaymentRepository paymentRepository,
        IReceiptRepository receiptRepository)
    {
        _paymentRepository = paymentRepository;
        _receiptRepository = receiptRepository;
    }

    public async Task<PaymentReceiptDto> Handle(GetReceiptByPaymentIdQuery request, CancellationToken cancellationToken)
    {
        var transaction = await _paymentRepository.GetByIdAsync(request.PaymentId, cancellationToken);
        if (transaction == null)
        {
            throw new NotFoundException(PaymentMessages.PaymentNotFound, ErrorCodes.PaymentNotFound);
        }

        var receipt = await _receiptRepository.GetByPaymentIdAsync(request.PaymentId, cancellationToken);
        if (receipt == null)
        {
            throw new NotFoundException(PaymentMessages.ReceiptNotFound, ErrorCodes.ReceiptNotFound);
        }

        return PaymentReceiptDto.FromEntity(receipt, transaction.TransactionReference);
    }
}
