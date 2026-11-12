using Grpc.Core;
using MediatR;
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
}
