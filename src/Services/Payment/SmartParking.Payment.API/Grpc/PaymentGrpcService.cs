using Grpc.Core;
using MediatR;
using SmartParking.Payment.Application.Features.Payments.Commands.SettleReservationRefund;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByBookingId;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentStatus;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Payment.API.Grpc;

/// <summary>
/// gRPC service exposing payment queries to other microservices.
/// </summary>
public class PaymentGrpcService : PaymentGrpc.PaymentGrpcBase
{
    private readonly ISender _sender;

    /// <summary>
    /// Initializes a new instance of PaymentGrpcService.
    /// </summary>
    /// <param name="sender">The MediatR sender.</param>
    public PaymentGrpcService(ISender sender)
    {
        _sender = sender;
    }

    /// <summary>
    /// Gets payment transaction details by booking/session reference ID.
    /// </summary>
    /// <param name="request">Request containing booking_id.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>Payment details response.</returns>
    public override async Task<GetPaymentByBookingIdResponse> GetPaymentByBookingId(
        GetPaymentByBookingIdRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.BookingId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "BookingId cannot be empty."));
        }

        var result = await _sender.Send(new GetPaymentByBookingIdQuery(request.BookingId), context.CancellationToken);
        if (result == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Payment not found for BookingId '{request.BookingId}'."));
        }

        return new GetPaymentByBookingIdResponse
        {
            PaymentId = result.PaymentId.ToString(),
            BookingId = result.BookingId,
            Status = result.Status,
            Amount = (double)result.Amount,
            PaymentMethod = result.PaymentMethod,
            PaidAt = result.PaidAt?.ToString("o") ?? string.Empty
        };
    }

    /// <summary>
    /// Gets status of a payment transaction by payment ID or transaction reference.
    /// </summary>
    /// <param name="request">Request containing payment_id.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>Payment status response.</returns>
    public override async Task<GetPaymentStatusResponse> GetPaymentStatus(
        GetPaymentStatusRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.PaymentId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "PaymentId cannot be empty."));
        }

        var query = request.PaymentId.Trim();
        var result = await _sender.Send(new GetPaymentStatusQuery(query), context.CancellationToken);
        if (result == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Payment transaction '{query}' not found."));
        }

        return new GetPaymentStatusResponse
        {
            PaymentId = result.PaymentId.ToString(),
            Status = result.Status,
            Message = result.Message
        };
    }

    /// <summary>
    /// Synchronously settles refundable deposits for a cancelled, expired, or double-paid reservation.
    /// </summary>
    /// <param name="request">Settlement request containing reservation ID, refund percent, and reason.</param>
    /// <param name="context">Server call context.</param>
    /// <returns>Settlement outcome broken down into wallet credit and counter cash refund amounts.</returns>
    public override async Task<SettleReservationRefundResponse> SettleReservationRefund(
        SettleReservationRefundRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ReservationId, out var reservationId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "ReservationId must be a valid GUID."));
        }

        var clampedPercent = Math.Clamp(request.RefundPercent, 0, 100);
        try
        {
            var result = await _sender.Send(
                new SettleReservationRefundCommand(reservationId, clampedPercent, request.Reason ?? string.Empty),
                context.CancellationToken);

            return new SettleReservationRefundResponse
            {
                RefundedAmount = (long)Math.Round(result.TotalRefunded, 0, MidpointRounding.AwayFromZero),
                WalletRefundedAmount = (long)Math.Round(result.WalletRefunded, 0, MidpointRounding.AwayFromZero),
                CashRefundQueuedAmount = (long)Math.Round(result.CashRefundQueued, 0, MidpointRounding.AwayFromZero),
                RefundChannel = result.RefundChannel
            };
        }
        catch (InvalidOperationException ex)
        {
            throw new RpcException(new Status(StatusCode.Unavailable, ex.Message));
        }
    }
}
