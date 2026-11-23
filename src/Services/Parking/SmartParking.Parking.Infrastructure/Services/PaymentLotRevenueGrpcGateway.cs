using System.Globalization;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Parking.Infrastructure.Services;

/// <summary>
/// gRPC gateway fetching aggregated lot revenue metrics and recent payment items from Payment Service.
/// </summary>
public sealed class PaymentLotRevenueGrpcGateway : ILotRevenueGateway
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(8);
    private readonly PaymentGrpc.PaymentGrpcClient _client;
    private readonly ILogger<PaymentLotRevenueGrpcGateway> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="PaymentLotRevenueGrpcGateway"/>.
    /// </summary>
    /// <param name="client">Payment gRPC client.</param>
    /// <param name="logger">Logger instance.</param>
    public PaymentLotRevenueGrpcGateway(
        PaymentGrpc.PaymentGrpcClient client,
        ILogger<PaymentLotRevenueGrpcGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<DashboardRevenueDto?> GetLotRevenueAsync(
        Guid parkingLotId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        int recentLimit = 25,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetLotRevenueAsync(
                new GetLotRevenueRequest
                {
                    ParkingLotId = parkingLotId.ToString(),
                    FromUtc = fromUtc.HasValue ? DateTime.SpecifyKind(fromUtc.Value, DateTimeKind.Utc).ToString("O") : string.Empty,
                    ToUtc = toUtc.HasValue ? DateTime.SpecifyKind(toUtc.Value, DateTimeKind.Utc).ToString("O") : string.Empty,
                    RecentLimit = recentLimit
                },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            var byMethod = response.ByMethod
                .Select(m => new RevenueByMethodDto(m.Method, m.Amount, m.Count))
                .ToList();

            var recent = response.Payments
                .Select(p =>
                {
                    _ = Guid.TryParse(p.Id, out var paymentId);
                    var paidAt = DateTime.TryParse(
                            p.PaidAtUtc,
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                            out var dt)
                        ? dt
                        : DateTime.UtcNow;

                    return new DashboardPaymentItemDto(
                        Id: paymentId,
                        TransactionReference: p.TransactionReference,
                        Amount: p.Amount,
                        RefundedAmount: p.RefundedAmount,
                        PaymentMethod: p.PaymentMethod,
                        PaymentType: p.PaymentType,
                        OrderReferenceId: p.OrderReferenceId,
                        PaidAtUtc: paidAt,
                        OrderInfo: p.OrderInfo,
                        VehiclePlate: p.VehiclePlate,
                        VehicleType: p.VehicleType,
                        TransactionType: p.TransactionType);
                })
                .ToList();

            return new DashboardRevenueDto(
                TotalRevenue: response.TotalRevenue,
                MonthlyRevenue: response.MonthlyRevenue,
                DailyRevenue: response.DailyRevenue,
                RangeRevenue: response.RangeRevenue,
                TotalRefunded: response.TotalRefunded,
                TotalTransactions: response.TotalTransactions,
                ByMethod: byMethod,
                RecentPayments: recent);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to fetch lot revenue from Payment gRPC for lot {ParkingLotId}.", parkingLotId);
            return null;
        }
    }
}
