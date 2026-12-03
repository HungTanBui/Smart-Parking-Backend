using MediatR;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentStatus;

public sealed record GetPaymentStatusQuery(string PaymentIdOrReference) : IRequest<PaymentStatusResult?>;

public sealed record PaymentStatusResult(
    Guid PaymentId,
    string Status,
    string Message);

public sealed class GetPaymentStatusHandler : IRequestHandler<GetPaymentStatusQuery, PaymentStatusResult?>
{
    private readonly IPaymentRepository _paymentRepository;

    public GetPaymentStatusHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    public async Task<PaymentStatusResult?> Handle(GetPaymentStatusQuery request, CancellationToken cancellationToken)
    {
        var key = request.PaymentIdOrReference.Trim();
        var transaction = Guid.TryParse(key, out var paymentGuid)
            ? await _paymentRepository.GetByIdAsync(paymentGuid, cancellationToken)
            : await _paymentRepository.GetByReferenceAsync(key, cancellationToken);

        if (transaction == null)
        {
            return null;
        }

        var message = transaction.FailureReason
            ?? (transaction.Status == PaymentStatus.Completed
                ? "Payment completed successfully."
                : "Payment in progress.");

        return new PaymentStatusResult(transaction.Id, transaction.Status.ToString(), message);
    }
}

