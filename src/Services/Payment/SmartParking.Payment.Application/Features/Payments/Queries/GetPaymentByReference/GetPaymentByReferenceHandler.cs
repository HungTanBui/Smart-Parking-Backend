using MediatR;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByReference;

/// <summary>
/// Handler for GetPaymentByReferenceQuery.
/// </summary>
public class GetPaymentByReferenceHandler : IRequestHandler<GetPaymentByReferenceQuery, PaymentTransactionDto?>
{
    private readonly IPaymentRepository _paymentRepository;

    /// <summary>
    /// Initializes a new instance of the GetPaymentByReferenceHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    public GetPaymentByReferenceHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    /// <summary>
    /// Handles lookup of payment transaction by reference.
    /// </summary>
    /// <param name="request">The query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transaction DTO if found, otherwise null.</returns>
    public async Task<PaymentTransactionDto?> Handle(GetPaymentByReferenceQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Reference))
            return null;

        var cleanRef = request.Reference.Trim();
        var transaction = await _paymentRepository.GetByReferenceAsync(cleanRef, cancellationToken)
                          ?? await _paymentRepository.GetByOrderReferenceIdAsync(cleanRef, cancellationToken);

        return PaymentAccess.CanView(transaction, request.RequesterId, request.IsAdmin)
            ? PaymentTransactionDto.FromEntity(transaction!)
            : null;
    }
}

