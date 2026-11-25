using MediatR;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetPendingCashRefunds;

/// <summary>
/// Lists the cash refunds still to be handed back at a lot.
/// </summary>
/// <param name="LotId">Lot to list.</param>
/// <param name="UserId">Caller id.</param>
/// <param name="IsAdmin">Caller has the Admin role.</param>
/// <param name="IsManager">Caller has the Manager role.</param>
/// <param name="IsStaff">Caller has the Staff role.</param>
public record GetPendingCashRefundsQuery(Guid LotId, Guid UserId, bool IsAdmin, bool IsManager, bool IsStaff)
    : IRequest<IReadOnlyList<CashRefundDto>>;

/// <summary>
/// One cash refund due at the counter.
/// </summary>
/// <param name="Id">Cash refund id; use it to mark it paid out.</param>
/// <param name="TransactionReference">Ledger reference of the refund.</param>
/// <param name="ReservationId">Booking the deposit belonged to.</param>
/// <param name="Amount">Cash to hand back in VND.</param>
/// <param name="CreatedAt">UTC time the refund became due.</param>
public record CashRefundDto(Guid Id, string TransactionReference, string? ReservationId, decimal Amount, DateTime CreatedAt);
