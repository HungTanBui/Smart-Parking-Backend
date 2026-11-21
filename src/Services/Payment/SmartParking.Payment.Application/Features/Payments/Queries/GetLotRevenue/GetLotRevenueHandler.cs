using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;

/// <summary>
/// Computes all-time, monthly, daily, and range net revenue, method breakdown, and recent payments for a parking lot.
/// </summary>
public sealed class GetLotRevenueHandler : IRequestHandler<GetLotRevenueQuery, LotRevenueResult>
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private static readonly string[] CanonicalMethods =
    [
        nameof(PaymentMethod.Wallet),
        nameof(PaymentMethod.PayOs),
        nameof(PaymentMethod.Vnpay),
        nameof(PaymentMethod.Cash)
    ];

    private readonly IPaymentRepository _paymentRepository;
    private readonly IWalletRepository _walletRepository;
    private readonly IBookingServiceGateway _bookingGateway;
    private readonly ISessionGateway _sessionGateway;
    private readonly ILogger<GetLotRevenueHandler> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="GetLotRevenueHandler"/>.
    /// </summary>
    /// <param name="paymentRepository">Payment transaction repository.</param>
    /// <param name="walletRepository">Wallet repository for wallet refund attribution.</param>
    /// <param name="bookingGateway">Booking gRPC gateway for reservation and subscription references.</param>
    /// <param name="sessionGateway">Session gRPC gateway for parking session IDs.</param>
    /// <param name="logger">Logger instance.</param>
    public GetLotRevenueHandler(
        IPaymentRepository paymentRepository,
        IWalletRepository walletRepository,
        IBookingServiceGateway bookingGateway,
        ISessionGateway sessionGateway,
        ILogger<GetLotRevenueHandler> logger)
    {
        _paymentRepository = paymentRepository;
        _walletRepository = walletRepository;
        _bookingGateway = bookingGateway;
        _sessionGateway = sessionGateway;
        _logger = logger;
    }

    /// <summary>
    /// Computes net revenue metrics and recent transactions for the requested parking lot.
    /// </summary>
    /// <param name="request">Query containing lot ID, optional UTC bounds, and recent payment limit.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Aggregated <see cref="LotRevenueResult"/>.</returns>
    public async Task<LotRevenueResult> Handle(GetLotRevenueQuery request, CancellationToken cancellationToken)
    {
        var referenceSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (request.ExtraReferenceIds != null)
        {
            foreach (var id in request.ExtraReferenceIds)
            {
                if (!string.IsNullOrWhiteSpace(id))
                    referenceSet.Add(id);
            }
        }

        var bookingRefsTask = FetchSafeBookingRefsAsync(request.ParkingLotId, cancellationToken);
        var sessionIdsTask = FetchSafeSessionIdsAsync(request.ParkingLotId, cancellationToken);
        await Task.WhenAll(bookingRefsTask, sessionIdsTask);

        foreach (var id in bookingRefsTask.Result)
        {
            if (!string.IsNullOrWhiteSpace(id))
                referenceSet.Add(id);
        }

        foreach (var id in sessionIdsTask.Result)
        {
            if (!string.IsNullOrWhiteSpace(id))
                referenceSet.Add(id);
        }

        var payments = await _paymentRepository.GetCompletedRevenuePaymentsForLotAsync(
            request.ParkingLotId,
            referenceSet.ToList(),
            cancellationToken);

        var txnRefs = payments
            .Select(p => p.TransactionReference)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var walletRefunds = await _walletRepository.GetRefundedAmountsByReferencesAsync(txnRefs, cancellationToken);
        var cashRefunds = await _paymentRepository.GetRefundedAmountsByTransactionReferencesAsync(txnRefs, cancellationToken);

        var vnNow = DateTime.UtcNow.Add(VietnamOffset);
        var vnDayStartUtc = new DateTime(vnNow.Year, vnNow.Month, vnNow.Day, 0, 0, 0, DateTimeKind.Utc).Subtract(VietnamOffset);
        var vnMonthStartUtc = new DateTime(vnNow.Year, vnNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).Subtract(VietnamOffset);

        long totalRevenue = 0;
        long monthlyRevenue = 0;
        long dailyRevenue = 0;
        long rangeRevenue = 0;
        long totalRefunded = 0;

        var methodStats = new Dictionary<string, (long Amount, int Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (var canonical in CanonicalMethods)
        {
            methodStats[canonical] = (0L, 0);
        }

        var mappedPayments = new List<LotPaymentRecord>(payments.Count);
        foreach (var p in payments)
        {
            var paidAtUtc = DateTime.SpecifyKind(p.PayDate ?? p.CreatedAt, DateTimeKind.Utc);
            var gross = (long)Math.Round(p.Amount, 0, MidpointRounding.AwayFromZero);
            var refundRaw =
                (walletRefunds.TryGetValue(p.TransactionReference, out var wr) ? wr : 0L) +
                (cashRefunds.TryGetValue(p.TransactionReference, out var cr) ? cr : 0L);
            var refunded = Math.Min(Math.Max(gross, 0L), Math.Max(refundRaw, 0L));
            var net = Math.Max(0L, gross - refunded);

            totalRevenue += net;
            totalRefunded += refunded;

            if (paidAtUtc >= vnMonthStartUtc)
                monthlyRevenue += net;
            if (paidAtUtc >= vnDayStartUtc)
                dailyRevenue += net;
            if ((!request.FromUtc.HasValue || paidAtUtc >= request.FromUtc.Value)
                && (!request.ToUtc.HasValue || paidAtUtc < request.ToUtc.Value))
            {
                rangeRevenue += net;
            }

            var methodKey = p.PaymentMethod.ToString();
            var current = methodStats.GetValueOrDefault(methodKey);
            methodStats[methodKey] = (current.Amount + net, current.Count + 1);

            mappedPayments.Add(new LotPaymentRecord(
                Id: p.Id,
                TransactionReference: p.TransactionReference,
                Amount: gross,
                RefundedAmount: refunded,
                PaymentMethod: methodKey,
                PaymentType: p.PaymentType.ToString(),
                OrderReferenceId: p.OrderReferenceId ?? string.Empty,
                PaidAtUtc: paidAtUtc,
                OrderInfo: p.OrderInfo));
        }

        var breakdown = CanonicalMethods
            .Select(m => new PaymentMethodRevenueItem(m, methodStats[m].Amount, methodStats[m].Count))
            .Concat(methodStats
                .Where(kv => !CanonicalMethods.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) && kv.Value.Count > 0)
                .Select(kv => new PaymentMethodRevenueItem(kv.Key, kv.Value.Amount, kv.Value.Count)))
            .ToList();

        var limit = request.RecentLimit <= 0 ? 25 : Math.Min(request.RecentLimit, 200);
        var recent = mappedPayments
            .OrderByDescending(p => p.PaidAtUtc)
            .Take(limit)
            .ToList();

        return new LotRevenueResult(
            TotalRevenue: totalRevenue,
            MonthlyRevenue: monthlyRevenue,
            DailyRevenue: dailyRevenue,
            RangeRevenue: rangeRevenue,
            TotalRefunded: totalRefunded,
            TotalTransactions: payments.Count,
            ByMethod: breakdown,
            Payments: recent);
    }

    /// <summary>
    /// Safely fetches Booking order reference IDs for a lot, logging and isolating non-cancellation failures.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Booking/subscription reference IDs, or empty on non-cancellation error.</returns>
    private async Task<IReadOnlyList<string>> FetchSafeBookingRefsAsync(Guid parkingLotId, CancellationToken cancellationToken)
    {
        try
        {
            return await _bookingGateway.GetLotOrderReferencesAsync(parkingLotId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to collect Booking references for lot {LotId}; continuing with Session and LotId attributions.", parkingLotId);
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Safely fetches Session IDs for a lot, logging and isolating non-cancellation failures.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Session IDs, or empty on non-cancellation error.</returns>
    private async Task<IReadOnlyList<string>> FetchSafeSessionIdsAsync(Guid parkingLotId, CancellationToken cancellationToken)
    {
        try
        {
            return await _sessionGateway.GetLotSessionIdsAsync(parkingLotId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to collect Session IDs for lot {LotId}; continuing with Booking and LotId attributions.", parkingLotId);
            return Array.Empty<string>();
        }
    }
}
