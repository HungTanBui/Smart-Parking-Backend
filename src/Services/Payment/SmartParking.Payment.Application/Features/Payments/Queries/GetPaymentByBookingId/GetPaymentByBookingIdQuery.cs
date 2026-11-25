using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using MediatR;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByBookingId;

/// <summary>
/// Query to retrieve the latest or matching payment transaction evidence for an order reference.
/// </summary>
/// <param name="BookingId">The reservation or subscription order identifier.</param>
/// <param name="PaymentType">Optional payment type filter (defaults to <c>BookingDeposit</c>).</param>
/// <param name="PaymentId">Optional specific payment transaction ID to verify.</param>
public sealed record GetPaymentByBookingIdQuery(
    string BookingId,
    string? PaymentType = null,
    Guid? PaymentId = null) : IRequest<PaymentByBookingResult?>;

/// <summary>
/// Payment evidence summary returned to internal callers.
/// </summary>
/// <param name="PaymentId">Payment transaction ID.</param>
/// <param name="BookingId">Associated order reference ID.</param>
/// <param name="Status">Current payment status name.</param>
/// <param name="Amount">Transaction amount in VND.</param>
/// <param name="PaymentMethod">Payment method name.</param>
/// <param name="PaidAt">Completion UTC timestamp, if paid.</param>
/// <param name="PaymentType">Payment category name.</param>
public sealed record PaymentByBookingResult(
    Guid PaymentId,
    string BookingId,
    string Status,
    decimal Amount,
    string PaymentMethod,
    DateTime? PaidAt,
    string PaymentType = "BookingDeposit");

/// <summary>
/// Handles querying payment evidence for a reservation or subscription order.
/// </summary>
public sealed class GetPaymentByBookingIdHandler : IRequestHandler<GetPaymentByBookingIdQuery, PaymentByBookingResult?>
{
    private readonly IPaymentRepository _paymentRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="GetPaymentByBookingIdHandler"/>.
    /// </summary>
    /// <param name="paymentRepository">Payment transaction repository.</param>
    public GetPaymentByBookingIdHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    /// <summary>
    /// Looks up completed or latest payment evidence matching the requested order reference, payment type, and optional payment ID.
    /// </summary>
    /// <param name="request">Lookup query containing booking/order reference and optional filters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching payment summary, or <c>null</c> when none matches.</returns>
    public async Task<PaymentByBookingResult?> Handle(GetPaymentByBookingIdQuery request, CancellationToken cancellationToken)
    {
        PaymentType expectedType;
        if (string.IsNullOrWhiteSpace(request.PaymentType))
        {
            expectedType = SmartParking.Payment.Domain.Enums.PaymentType.BookingDeposit;
        }
        else if (!Enum.TryParse<PaymentType>(request.PaymentType.Trim(), ignoreCase: true, out expectedType))
        {
            return null;
        }

        PaymentTransaction? transaction;
        if (request.PaymentId.HasValue)
        {
            transaction = await _paymentRepository.GetByIdAsync(request.PaymentId.Value, cancellationToken);
            if (transaction == null ||
                !string.Equals(transaction.OrderReferenceId, request.BookingId, StringComparison.OrdinalIgnoreCase) ||
                transaction.PaymentType != expectedType)
            {
                return null;
            }
        }
        else
        {
            var completed = await _paymentRepository.GetCompletedByOrderReferenceIdAsync(
                request.BookingId,
                expectedType,
                cancellationToken);

            transaction = completed is { Count: > 0 }
                ? completed[^1]
                : await _paymentRepository.GetLatestByOrderReferenceIdAndTypeAsync(
                    request.BookingId,
                    expectedType,
                    cancellationToken);
        }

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
            transaction.PayDate,
            transaction.PaymentType.ToString());
    }
}

