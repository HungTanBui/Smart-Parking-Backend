using MediatR;

namespace SmartParking.Payment.Application.Features.Payments.Commands.MarkCashRefundPaidOut;

/// <summary>
/// Marks a cash refund as handed back at the counter.
/// </summary>
/// <param name="CashRefundId">Cash refund id.</param>
/// <param name="StaffUserId">Caller who paid the cash out.</param>
/// <param name="IsAdmin">Caller has the Admin role.</param>
/// <param name="IsManager">Caller has the Manager role.</param>
/// <param name="IsStaff">Caller has the Staff role.</param>
/// <param name="Note">Optional note.</param>
public record MarkCashRefundPaidOutCommand(
    Guid CashRefundId,
    Guid StaffUserId,
    bool IsAdmin,
    bool IsManager,
    bool IsStaff,
    string? Note = null) : IRequest<MarkCashRefundPaidOutResult>;

/// <summary>
/// Result of paying a cash refund out.
/// </summary>
/// <param name="Id">Cash refund id.</param>
/// <param name="Amount">Cash handed back in VND.</param>
/// <param name="Status">Always Completed.</param>
/// <param name="PaidOutAt">UTC time of the payout.</param>
public record MarkCashRefundPaidOutResult(Guid Id, decimal Amount, string Status, DateTime PaidOutAt);
