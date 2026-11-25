using MediatR;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentById;

/// <summary>
/// Handler for <see cref="GetPaymentByIdQuery"/> with lot-scoped cash authorization for staff/managers.
/// </summary>
public class GetPaymentByIdHandler : IRequestHandler<GetPaymentByIdQuery, PaymentTransactionDto?>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IParkingLotGateway? _parkingLotGateway;

    /// <summary>
    /// Initializes a new instance of <see cref="GetPaymentByIdHandler"/>.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    /// <param name="parkingLotGateway">Optional parking lot gateway for counter cash access checks.</param>
    public GetPaymentByIdHandler(
        IPaymentRepository paymentRepository,
        IParkingLotGateway? parkingLotGateway = null)
    {
        _paymentRepository = paymentRepository;
        _parkingLotGateway = parkingLotGateway;
    }

    /// <summary>
    /// Handles lookup of payment transaction by ID, returning null unless the caller is authorized to view it.
    /// </summary>
    /// <param name="request">The query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Transaction DTO if authorized, otherwise null.</returns>
    public async Task<PaymentTransactionDto?> Handle(GetPaymentByIdQuery request, CancellationToken cancellationToken)
    {
        var transaction = await _paymentRepository.GetByIdAsync(request.PaymentId, cancellationToken);
        if (PaymentAccess.CanView(transaction, request.RequesterId, request.IsAdmin))
        {
            return PaymentTransactionDto.FromEntity(transaction!);
        }

        if (transaction != null
            && transaction.PaymentMethod == PaymentMethod.Cash
            && transaction.LotId.HasValue
            && request.RequesterId.HasValue
            && _parkingLotGateway != null)
        {
            if (request.IsManager)
            {
                var managerId = await _parkingLotGateway.GetLotManagerIdAsync(transaction.LotId.Value, cancellationToken);
                if (managerId == request.RequesterId.Value)
                {
                    return PaymentTransactionDto.FromEntity(transaction);
                }
            }

            if (request.IsStaff)
            {
                var isOnDuty = await _parkingLotGateway.IsStaffOnDutyAsync(request.RequesterId.Value, transaction.LotId.Value, cancellationToken);
                if (isOnDuty)
                {
                    return PaymentTransactionDto.FromEntity(transaction);
                }
            }
        }

        return null;
    }
}
