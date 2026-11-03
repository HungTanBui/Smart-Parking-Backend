using MediatR;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;

/// <summary>
/// Query to retrieve a payment transaction by its primary GUID.
/// </summary>
public record GetPaymentByIdQuery(Guid PaymentId) : IRequest<PaymentTransactionDto?>;

/// <summary>
/// Handler for GetPaymentByIdQuery.
/// </summary>
public class GetPaymentByIdHandler : IRequestHandler<GetPaymentByIdQuery, PaymentTransactionDto?>
{
    private readonly IPaymentRepository _paymentRepository;

    /// <summary>
    /// Initializes a new instance of the GetPaymentByIdHandler.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    public GetPaymentByIdHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    /// <summary>
    /// Handles lookup of payment transaction by ID.
    /// </summary>
    /// <param name="request">The query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transaction DTO if found, otherwise null.</returns>
    public async Task<PaymentTransactionDto?> Handle(GetPaymentByIdQuery request, CancellationToken cancellationToken)
    {
        var transaction = await _paymentRepository.GetByIdAsync(request.PaymentId, cancellationToken);
        return transaction != null ? PaymentTransactionDto.FromEntity(transaction) : null;
    }
}

