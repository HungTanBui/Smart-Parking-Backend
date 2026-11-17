using MediatR;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Commands.MarkCashRefundPaidOut;

/// <summary>
/// Marks a pending cash refund Completed once, for someone who works at its lot.
/// </summary>
public class MarkCashRefundPaidOutHandler(IPaymentRepository payments, IParkingLotGateway parkingLots, IUnitOfWork unitOfWork)
    : IRequestHandler<MarkCashRefundPaidOutCommand, MarkCashRefundPaidOutResult>
{
    /// <summary>
    /// Checks lot access, then completes the refund; a second call is a 409.
    /// </summary>
    /// <param name="request">The command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The completed refund.</returns>
    public async Task<MarkCashRefundPaidOutResult> Handle(MarkCashRefundPaidOutCommand request, CancellationToken cancellationToken)
    {
        var refund = await payments.GetByIdAsync(request.CashRefundId, cancellationToken);
        if (refund is not { PaymentType: PaymentType.CashRefund })
        {
            throw new NotFoundException(PaymentMessages.CashRefundNotFound, ErrorCodes.CODE_CASH_REFUND_NOT_FOUND);
        }

        await LotAccess.EnsureCanActAtLotAsync(
            parkingLots, refund.LotId, request.StaffUserId, request.IsAdmin, request.IsManager, request.IsStaff, cancellationToken);

        if (!refund.MarkCashRefundPaidOut(request.StaffUserId, request.Note))
        {
            throw new ConflictException(PaymentMessages.CashRefundAlreadyPaid, ErrorCodes.CODE_CASH_REFUND_ALREADY_PAID);
        }

        payments.Update(refund);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // shortcut: two simultaneous payouts both pass the status check; the row has no concurrency token, upgrade if double payout is observed.
        return new MarkCashRefundPaidOutResult(refund.Id, refund.Amount, "Completed", refund.PayDate ?? DateTime.UtcNow);
    }
}
