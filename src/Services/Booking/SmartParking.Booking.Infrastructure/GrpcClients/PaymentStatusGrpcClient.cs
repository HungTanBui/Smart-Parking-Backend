using System.Globalization;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Booking.Infrastructure.GrpcClients;

/// <summary>
/// Calls Payment Service over gRPC to inspect the payment status of a booking.
/// </summary>
public class PaymentStatusGrpcClient : IPaymentStatusClient
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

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
}
