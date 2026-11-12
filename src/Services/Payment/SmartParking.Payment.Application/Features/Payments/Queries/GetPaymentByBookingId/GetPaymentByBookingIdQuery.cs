using MediatR;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByBookingId;

public sealed record GetPaymentByBookingIdQuery(string BookingId) : IRequest<PaymentByBookingResult?>;

public sealed record PaymentByBookingResult(
    Guid PaymentId,
    string BookingId,
    string Status,
    decimal Amount,
    string PaymentMethod,
    DateTime? PaidAt);

public sealed class GetPaymentByBookingIdHandler : IRequestHandler<GetPaymentByBookingIdQuery, PaymentByBookingResult?>
{
    private readonly IPaymentRepository _paymentRepository;

    public GetPaymentByBookingIdHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    public async Task<PaymentByBookingResult?> Handle(GetPaymentByBookingIdQuery request, CancellationToken cancellationToken)
    {
        var transaction = await _paymentRepository.GetByOrderReferenceIdAsync(request.BookingId, cancellationToken);
        if (transaction == null)
        {
            return null;
        }

        return new PaymentByBookingResult(
            transaction.Id,
            transaction.OrderReferenceId ?? string.Empty,
            transaction.Status.ToString(),
            transaction.Amount,
            transaction.PaymentMethod.ToString(),
            transaction.PayDate);
    }
}

