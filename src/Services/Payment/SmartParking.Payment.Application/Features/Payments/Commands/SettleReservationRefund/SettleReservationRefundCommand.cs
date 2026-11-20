using MediatR;
using SmartParking.Payment.Application.Common.Services;

namespace SmartParking.Payment.Application.Features.Payments.Commands.SettleReservationRefund;

/// <summary>
/// Command to synchronously settle refundable deposits for a reservation (wallet credit or counter cash refund queue).
/// </summary>
/// <param name="ReservationId">Target reservation identifier.</param>
/// <param name="RefundPercent">Percentage (0-100) to refund.</param>
/// <param name="Reason">Short reason stored on wallet/cash refund records.</param>
public sealed record SettleReservationRefundCommand(
    Guid ReservationId,
    int RefundPercent,
    string Reason) : IRequest<ReservationRefundResult>;

/// <summary>
/// Handles <see cref="SettleReservationRefundCommand"/> by delegating to <see cref="IReservationRefundService"/>.
/// </summary>
public sealed class SettleReservationRefundHandler : IRequestHandler<SettleReservationRefundCommand, ReservationRefundResult>
{
    private readonly IReservationRefundService _refunds;

    /// <summary>
    /// Initializes a new instance of <see cref="SettleReservationRefundHandler"/>.
    /// </summary>
    /// <param name="refunds">Reservation refund settlement service.</param>
    public SettleReservationRefundHandler(IReservationRefundService refunds)
    {
        _refunds = refunds;
    }

    /// <summary>
    /// Executes deposit settlement for the reservation and returns channel totals.
    /// </summary>
    /// <param name="request">Settlement command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Settlement outcome broken down by channel.</returns>
    public Task<ReservationRefundResult> Handle(SettleReservationRefundCommand request, CancellationToken cancellationToken)
        => _refunds.SettleWithDetailsAsync(request.ReservationId, request.RefundPercent, request.Reason, cancellationToken);
}
