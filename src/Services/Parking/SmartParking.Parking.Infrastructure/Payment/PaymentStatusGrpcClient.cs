using System.Globalization;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.Common.Exceptions;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Parking.Infrastructure.Payment;

/// <summary>Payment Service's <c>GetPaymentByBookingId</c> over gRPC (port 5107).</summary>
public class PaymentStatusGrpcClient : IPaymentStatusClient
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

    private readonly PaymentGrpc.PaymentGrpcClient _client;
    private readonly ILogger<PaymentStatusGrpcClient> _logger;

    public PaymentStatusGrpcClient(PaymentGrpc.PaymentGrpcClient client, ILogger<PaymentStatusGrpcClient> logger)
    {
        _client = client;
        _logger = logger;
    }

    public async Task<PaymentStatusInfo?> GetLatestForReservationAsync(Guid reservationId, CancellationToken cancellationToken)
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
            // Payment stores VND as decimal and sends a double; amounts are whole VND, so rounding is exact.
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
