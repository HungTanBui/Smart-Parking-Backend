using MediatR;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Payment.Application.Features.Payments.Commands.MarkCashRefundPaidOut;

/// <summary>
/// Marks a pending cash refund Completed once, for someone who works at its lot.
/// </summary>
public class MarkCashRefundPaidOutHandler(
    IPaymentRepository payments,
    IParkingLotGateway parkingLots,
    IUnitOfWork unitOfWork,
    IAuditTrail? auditTrail = null)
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

        if (refund.Status != PaymentStatus.Pending
            || !await payments.TryClaimCashRefundAsync(refund.Id, cancellationToken)
            || !refund.MarkCashRefundPaidOut(request.StaffUserId, request.Note))
        {
            throw new ConflictException(PaymentMessages.CashRefundAlreadyPaid, ErrorCodes.CODE_CASH_REFUND_ALREADY_PAID);
        }

        payments.Update(refund);
        auditTrail?.Record(new AuditEntry(AuditModules.Payment, AuditActions.RefundCashPaidOut, "PaymentTransaction", refund.Id.ToString())
        {
            LotId = refund.LotId,
            Reason = request.Note,
            Before = new { status = nameof(PaymentStatus.Pending) },
            After = new { status = nameof(PaymentStatus.Completed), amountVnd = refund.Amount }
        });
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (refund.LotId is { } refundLotId && refundLotId != Guid.Empty)
        {
            await parkingLots.NotifyLotRevenueChangedAsync(refundLotId, "cash_refund", cancellationToken);
        }

        return new MarkCashRefundPaidOutResult(refund.Id, refund.Amount, "Completed", refund.PayDate ?? DateTime.UtcNow);
    }
}
