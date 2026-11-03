using Grpc.Core;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Payment.API.Grpc;

/// <summary>
/// gRPC service exposing payment queries to other microservices.
/// </summary>
public class PaymentGrpcService : PaymentGrpc.PaymentGrpcBase
{
    private readonly IPaymentRepository _paymentRepository;

    /// <summary>
    /// Initializes a new instance of PaymentGrpcService.
    /// </summary>
    /// <param name="paymentRepository">The payment repository.</param>
    public PaymentGrpcService(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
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

        var transaction = await _paymentRepository.GetByOrderReferenceIdAsync(request.BookingId, context.CancellationToken);
        if (transaction == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Payment not found for BookingId '{request.BookingId}'."));
        }

        return new GetPaymentByBookingIdResponse
        {
            PaymentId = transaction.Id.ToString(),
            BookingId = transaction.OrderReferenceId ?? string.Empty,
            Status = transaction.Status.ToString(),
            Amount = (double)transaction.Amount,
            PaymentMethod = transaction.PaymentMethod.ToString(),
            PaidAt = transaction.PayDate?.ToString("o") ?? string.Empty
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
        var transaction = Guid.TryParse(query, out var paymentGuid)
            ? await _paymentRepository.GetByIdAsync(paymentGuid, context.CancellationToken)
            : await _paymentRepository.GetByReferenceAsync(query, context.CancellationToken);

        if (transaction == null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Payment transaction '{query}' not found."));
        }

        return new GetPaymentStatusResponse
        {
            PaymentId = transaction.Id.ToString(),
            Status = transaction.Status.ToString(),
            Message = transaction.FailureReason ?? (transaction.Status == Domain.Enums.PaymentStatus.Completed ? "Payment completed successfully." : "Payment in progress.")
        };
    }
}

