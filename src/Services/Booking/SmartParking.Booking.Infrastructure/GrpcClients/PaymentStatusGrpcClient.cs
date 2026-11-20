using System.Globalization;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Booking.Infrastructure.GrpcClients;

/// <summary>
/// Calls Payment Service over gRPC to inspect payment status and trigger deposit settlement.
/// </summary>
public class PaymentStatusGrpcClient : IPaymentStatusClient
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan SettlementTimeout = TimeSpan.FromSeconds(5);

    private readonly PaymentGrpc.PaymentGrpcClient _client;
    private readonly ILogger<PaymentStatusGrpcClient> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="PaymentStatusGrpcClient"/>.
    /// </summary>
    /// <param name="client">The generated Payment gRPC client.</param>
    /// <param name="logger">Logger.</param>
    public PaymentStatusGrpcClient(PaymentGrpc.PaymentGrpcClient client, ILogger<PaymentStatusGrpcClient> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<PaymentStatusInfo?> GetLatestForReservationAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetPaymentByBookingIdAsync(
                new GetPaymentByBookingIdRequest { BookingId = reservationId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            DateTime? paidAt = DateTime.TryParse(response.PaidAt, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed
                : null;

            return new PaymentStatusInfo(response.Status, (long)Math.Round(response.Amount), paidAt);
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.NotFound or StatusCode.InvalidArgument)
        {
            return null;
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "Payment gRPC GetPaymentByBookingId failed for {ReservationId} ({StatusCode})", reservationId, ex.StatusCode);
            throw new ServiceUnavailableException("Chưa kiểm tra được thanh toán vì dịch vụ thanh toán đang bận. Vui lòng thử lại sau ít phút.");
        }
    }

    /// <summary>
    /// Calls Payment Service over gRPC to settle refundable deposits synchronously after Booking state changes commit.
    /// Logs and returns <c>null</c> on transient gRPC errors so asynchronous RabbitMQ/outbox retries can finish settlement.
    /// </summary>
    /// <param name="reservationId">Reservation identifier.</param>
    /// <param name="refundPercent">Refund percentage (0-100).</param>
    /// <param name="reason">Short reason recorded on wallet/cash refund entries.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Settlement totals and channel, or <c>null</c> if gRPC call failed.</returns>
    public async Task<DepositSettlementResult?> SettleReservationDepositsAsync(
        Guid reservationId,
        int refundPercent,
        string reason,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.SettleReservationRefundAsync(
                new SettleReservationRefundRequest
                {
                    ReservationId = reservationId.ToString(),
                    RefundPercent = Math.Clamp(refundPercent, 0, 100),
                    Reason = reason
                },
                deadline: DateTime.UtcNow.Add(SettlementTimeout),
                cancellationToken: cancellationToken);

            return new DepositSettlementResult(
                response.RefundedAmount,
                response.WalletRefundedAmount,
                response.CashRefundQueuedAmount,
                string.IsNullOrWhiteSpace(response.RefundChannel) ? "None" : response.RefundChannel);
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(
                ex,
                "Payment gRPC SettleReservationRefund failed for {ReservationId} ({StatusCode}); outbox will retry if RabbitMQ is enabled",
                reservationId,
                ex.StatusCode);
            return null;
        }
    }
}
