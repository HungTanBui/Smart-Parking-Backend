using System.Globalization;
using Microsoft.Extensions.Logging;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Parking.Infrastructure.Services;

/// <summary>
/// gRPC gateway fetching aggregated lot revenue metrics, report breakdowns, and payment rows from Payment Service.
/// </summary>
public sealed class PaymentLotRevenueGrpcGateway : ILotRevenueGateway
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan ReportCallTimeout = TimeSpan.FromSeconds(30);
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

            var dailyBreakdown = response.DailyBreakdown
                .Select(d => new DailyRevenueDto(d.Date, d.NetRevenue, d.RefundedAmount, d.TransactionCount))
                .ToList();

            var byPaymentType = response.ByPaymentType
                .Select(t => new RevenueByTypeDto(t.PaymentType, t.Amount, t.Count))
                .ToList();

            var recent = response.Payments.Select(MapPaymentItem).ToList();
            var availableYears = response.AvailableYears.Distinct().OrderByDescending(y => y).ToList();
            var availableMonths = response.AvailableMonths
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Distinct(StringComparer.Ordinal)
                .OrderByDescending(m => m, StringComparer.Ordinal)
                .ToList();

            return new DashboardRevenueDto(
                TotalRevenue: response.TotalRevenue,
                MonthlyRevenue: response.MonthlyRevenue,
                DailyRevenue: response.DailyRevenue,
                RangeRevenue: response.RangeRevenue,
                TotalRefunded: response.TotalRefunded,
                TotalTransactions: response.TotalTransactions,
                ByMethod: byMethod,
                RecentPayments: recent,
                AvailableYears: availableYears.Count > 0 ? availableYears : null,
                AvailableMonths: availableMonths.Count > 0 ? availableMonths : null,
                DailyBreakdown: dailyBreakdown,
                ByPaymentType: byPaymentType);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to fetch lot revenue from Payment gRPC for lot {ParkingLotId}.", parkingLotId);
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<LotRevenueReportDto?> GetLotRevenueReportAsync(
        Guid parkingLotId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _client.GetLotRevenueReportAsync(
                new GetLotRevenueReportRequest
                {
                    ParkingLotId = parkingLotId.ToString(),
                    FromUtc = fromUtc.HasValue ? DateTime.SpecifyKind(fromUtc.Value, DateTimeKind.Utc).ToString("O") : string.Empty,
                    ToUtc = toUtc.HasValue ? DateTime.SpecifyKind(toUtc.Value, DateTimeKind.Utc).ToString("O") : string.Empty
                },
                deadline: DateTime.UtcNow.Add(ReportCallTimeout),
                cancellationToken: cancellationToken);

            var availableYears = response.AvailableYears.Distinct().OrderByDescending(y => y).ToList();
            var availableMonths = response.AvailableMonths
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Distinct(StringComparer.Ordinal)
                .OrderByDescending(m => m, StringComparer.Ordinal)
                .ToList();
            var byMethod = response.ByMethod
                .Select(m => new ReportMethodRevenueDto(m.Method, m.GrossAmount, m.RefundedAmount, m.NetAmount, m.Count))
                .ToList();
            var byTxType = response.ByTransactionType
                .Select(t => new ReportTransactionTypeRevenueDto(t.TransactionType, t.GrossAmount, t.RefundedAmount, t.NetAmount, t.Count))
                .ToList();
            var payments = response.Payments.Select(MapPaymentItem).ToList();

            return new LotRevenueReportDto(
                GrossRevenue: response.GrossRevenue,
                TotalRefunded: response.TotalRefunded,
                NetRevenue: response.NetRevenue,
                TotalTransactions: response.TotalTransactions,
                AvailableYears: availableYears,
                ByMethod: byMethod,
                ByTransactionType: byTxType,
                Payments: payments,
                AvailableMonths: availableMonths);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to fetch lot revenue report from Payment gRPC for lot {ParkingLotId}.", parkingLotId);
            return null;
        }
    }

    /// <summary>
    /// Maps a protobuf <see cref="LotPaymentItem"/> into a <see cref="DashboardPaymentItemDto"/>.
    /// </summary>
    /// <param name="p">Protobuf payment item returned by Payment Service.</param>
    /// <returns>Mapped <see cref="DashboardPaymentItemDto"/>.</returns>
    private static DashboardPaymentItemDto MapPaymentItem(LotPaymentItem p)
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
    }
}
