using MediatR;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPendingCashRefunds;

/// <summary>
/// Returns the pending cash refunds of a lot to someone who works there.
/// </summary>
public class GetPendingCashRefundsHandler(IPaymentRepository payments, IParkingLotGateway parkingLots)
    : IRequestHandler<GetPendingCashRefundsQuery, IReadOnlyList<CashRefundDto>>
{
    /// <summary>
    /// Checks lot access, then lists the pending cash refunds.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Pending cash refunds, oldest first.</returns>
    public async Task<IReadOnlyList<CashRefundDto>> Handle(GetPendingCashRefundsQuery request, CancellationToken cancellationToken)
    {
        await LotAccess.EnsureCanActAtLotAsync(
            parkingLots, request.LotId, request.UserId, request.IsAdmin, request.IsManager, request.IsStaff, cancellationToken);

        // TODO: Add pagination or a cap to GetPendingCashRefundsByLotAsync so unbounded pending refunds are not returned in a single response.
        var items = await payments.GetPendingCashRefundsByLotAsync(request.LotId, cancellationToken);
        return items.Select(x => new CashRefundDto(x.Id, x.OrderReferenceId, x.Amount, x.CreatedAt)).ToList();
    }
}
