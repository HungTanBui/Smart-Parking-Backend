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

    /// <summary>
    /// Retrieves the latest BookingDeposit payment status for a reservation.
    /// </summary>
    /// <param name="reservationId">Reservation identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment evidence info, or <c>null</c> when no deposit exists.</returns>
    public Task<PaymentStatusInfo?> GetLatestForReservationAsync(Guid reservationId, CancellationToken cancellationToken = default) =>
        GetPaymentEvidenceAsync(reservationId, "BookingDeposit", null, cancellationToken);

    /// <summary>
    /// Retrieves payment evidence for a reservation or subscription order matching the expected payment type
    /// and optional payment transaction ID.
    /// </summary>
    /// <param name="orderReferenceId">Reservation or subscription order identifier.</param>
    /// <param name="expectedPaymentType">Expected payment category (BookingDeposit or MonthlySubscription).</param>
    /// <param name="paymentTransactionId">Optional specific payment transaction ID to match.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Payment evidence info, or <c>null</c> when Payment reports NotFound.</returns>
    public async Task<PaymentStatusInfo?> GetPaymentEvidenceAsync(
        Guid orderReferenceId,
        string expectedPaymentType,
        Guid? paymentTransactionId = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetPaymentByBookingIdAsync(
                new GetPaymentByBookingIdRequest
                {
                    BookingId = orderReferenceId.ToString(),
                    PaymentType = expectedPaymentType ?? string.Empty,
                    PaymentId = paymentTransactionId?.ToString() ?? string.Empty
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            DateTime? paidAt = DateTime.TryParse(response.PaidAt, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed)
                ? parsed
                : null;
            Guid? parsedPaymentId = Guid.TryParse(response.PaymentId, out var pid) ? pid : null;
            var responsePaymentType = string.IsNullOrWhiteSpace(response.PaymentType) ? null : response.PaymentType;

            return new PaymentStatusInfo(response.Status, (long)Math.Round(response.Amount), paidAt, parsedPaymentId, responsePaymentType);
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.NotFound or StatusCode.InvalidArgument)
        {
            return null;
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "Payment gRPC GetPaymentByBookingId failed for {OrderReferenceId} ({StatusCode})", orderReferenceId, ex.StatusCode);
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

    /// <inheritdoc/>
    public async Task<(bool Valid, long DiscountAmount, string? Message)> ValidateLoyaltyVoucherAsync(
        Guid userId,
        string voucherCode,
        long orderAmountVnd,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.ValidateLoyaltyVoucherAsync(
                new ValidateLoyaltyVoucherRequest
                {
                    UserId = userId.ToString(),
                    VoucherCode = voucherCode ?? string.Empty,
                    OrderAmountVnd = orderAmountVnd
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            return (response.Valid, response.DiscountAmount, string.IsNullOrWhiteSpace(response.Message) ? null : response.Message);
        }
        catch (RpcException ex)
        {
            _logger.LogWarning(ex, "Payment gRPC ValidateLoyaltyVoucher failed for {UserId} ({StatusCode})", userId, ex.StatusCode);
            throw new ServiceUnavailableException("Chưa kiểm tra được mã voucher vì dịch vụ thanh toán đang bận. Vui lòng thử lại sau ít phút.");
        }
    }
}
