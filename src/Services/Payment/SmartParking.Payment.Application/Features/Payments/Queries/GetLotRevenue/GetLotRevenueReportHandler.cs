using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;

/// <summary>
/// Handles <see cref="GetLotRevenueReportQuery"/> by computing period-scoped revenue breakdowns
/// and returning the complete transaction ledger for Excel report generation.
/// </summary>
public sealed class GetLotRevenueReportHandler : IRequestHandler<GetLotRevenueReportQuery, LotRevenueReportResult>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IWalletRepository _walletRepository;
    private readonly IBookingServiceGateway _bookingGateway;
    private readonly ISessionGateway _sessionGateway;
    private readonly ILogger<GetLotRevenueReportHandler> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="GetLotRevenueReportHandler"/>.
    /// </summary>
    /// <param name="paymentRepository">Payment transaction repository.</param>
    /// <param name="walletRepository">Wallet repository for wallet refund attribution.</param>
    /// <param name="bookingGateway">Booking gRPC gateway for reservation and subscription references.</param>
    /// <param name="sessionGateway">Session gRPC gateway for parking session IDs.</param>
    /// <param name="logger">Logger instance.</param>
    public GetLotRevenueReportHandler(
        IPaymentRepository paymentRepository,
        IWalletRepository walletRepository,
        IBookingServiceGateway bookingGateway,
        ISessionGateway sessionGateway,
        ILogger<GetLotRevenueReportHandler> logger)
    {
        _paymentRepository = paymentRepository;
        _walletRepository = walletRepository;
        _bookingGateway = bookingGateway;
        _sessionGateway = sessionGateway;
        _logger = logger;
    }

    /// <summary>
    /// Computes period-scoped gross/refunded/net revenue, method breakdown, transaction-type breakdown,
    /// available Vietnam-time years, and full transaction list ordered newest first.
    /// </summary>
    /// <param name="request">Report query containing lot ID and optional inclusive start / exclusive end UTC bounds.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Period-scoped <see cref="LotRevenueReportResult"/>.</returns>
    public async Task<LotRevenueReportResult> Handle(GetLotRevenueReportQuery request, CancellationToken cancellationToken)
    {
        var collected = await LotRevenueCollector.CollectAsync(
            request.ParkingLotId,
            request.ExtraReferenceIds,
            _paymentRepository,
            _walletRepository,
            _bookingGateway,
            _sessionGateway,
            _logger,
            cancellationToken);

        var filtered = collected.Payments
            .Where(p => (!request.FromUtc.HasValue || p.PaidAtUtc >= request.FromUtc.Value)
                && (!request.ToUtc.HasValue || p.PaidAtUtc < request.ToUtc.Value))
            .OrderByDescending(p => p.PaidAtUtc)
            .ToList();

        long grossRevenue = 0;
        long totalRefunded = 0;
        long netRevenue = 0;

        var methodStats = new Dictionary<string, (long Gross, long Refunded, long Net, int Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (var canonical in LotRevenueCollector.CanonicalMethods)
        {
            methodStats[canonical] = (0L, 0L, 0L, 0);
        }

        var txTypeStats = new Dictionary<string, (long Gross, long Refunded, long Net, int Count)>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in filtered)
        {
            var net = Math.Max(0L, item.Amount - item.RefundedAmount);
            grossRevenue += item.Amount;
            totalRefunded += item.RefundedAmount;
            netRevenue += net;

            var mCur = methodStats.GetValueOrDefault(item.PaymentMethod);
            methodStats[item.PaymentMethod] = (mCur.Gross + item.Amount, mCur.Refunded + item.RefundedAmount, mCur.Net + net, mCur.Count + 1);

            var typeKey = string.IsNullOrWhiteSpace(item.TransactionType) ? item.PaymentType : item.TransactionType;
            var tCur = txTypeStats.GetValueOrDefault(typeKey);
            txTypeStats[typeKey] = (tCur.Gross + item.Amount, tCur.Refunded + item.RefundedAmount, tCur.Net + net, tCur.Count + 1);
        }

        var byMethod = LotRevenueCollector.CanonicalMethods
            .Select(m => new ReportMethodBreakdown(m, methodStats[m].Gross, methodStats[m].Refunded, methodStats[m].Net, methodStats[m].Count))
            .Concat(methodStats
                .Where(kv => !LotRevenueCollector.CanonicalMethods.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) && kv.Value.Count > 0)
                .Select(kv => new ReportMethodBreakdown(kv.Key, kv.Value.Gross, kv.Value.Refunded, kv.Value.Net, kv.Value.Count)))
            .ToList();

        var byTxType = txTypeStats
            .Select(kv => new ReportTransactionTypeBreakdown(kv.Key, kv.Value.Gross, kv.Value.Refunded, kv.Value.Net, kv.Value.Count))
            .OrderByDescending(x => x.NetAmount)
            .ThenByDescending(x => x.Count)
            .ToList();

        return new LotRevenueReportResult(
            GrossRevenue: grossRevenue,
            TotalRefunded: totalRefunded,
            NetRevenue: netRevenue,
            TotalTransactions: filtered.Count,
            AvailableYears: collected.AvailableYears,
            ByMethod: byMethod,
            ByTransactionType: byTxType,
            Payments: filtered,
            AvailableMonths: collected.AvailableMonths);
    }
}
