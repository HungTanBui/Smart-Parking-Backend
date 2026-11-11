using MediatR;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetDebtPaymentBySession;

/// <summary>
/// Handler for GetDebtPaymentBySessionQuery.
/// </summary>
public class GetDebtPaymentBySessionHandler : IRequestHandler<GetDebtPaymentBySessionQuery, PaymentTransactionDto?>
{
    private readonly IPaymentRepository _paymentRepository;

    public GetDebtPaymentBySessionHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    public async Task<PaymentTransactionDto?> Handle(
        GetDebtPaymentBySessionQuery request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SessionId))
        {
            return null;
        }

        var transaction = await _paymentRepository.GetLatestByOrderReferenceIdAndTypeAsync(
            request.SessionId.Trim(),
            PaymentType.DebtSettlement,
            cancellationToken);

        return PaymentAccess.CanView(transaction, request.RequesterId, request.IsAdmin)
            ? PaymentTransactionDto.FromEntity(transaction!)
            : null;
    }
}

