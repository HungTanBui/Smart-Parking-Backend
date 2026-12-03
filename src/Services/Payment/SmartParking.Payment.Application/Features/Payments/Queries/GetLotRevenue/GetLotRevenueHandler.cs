using System.Globalization;
using System.Text.RegularExpressions;
using MediatR;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;

/// <summary>
/// Computes all-time, monthly, daily, and range net revenue, method breakdown, and recent payments for a parking lot.
/// </summary>
public sealed class GetLotRevenueHandler : IRequestHandler<GetLotRevenueQuery, LotRevenueResult>
{
    private readonly IPaymentRepository _paymentRepository;
    private readonly IWalletRepository _walletRepository;
    private readonly IBookingServiceGateway _bookingGateway;
    private readonly ISessionGateway _sessionGateway;
    private readonly ILogger<GetLotRevenueHandler> _logger;
    private readonly ILotRevenueSnapshotCache? _snapshotCache;

    /// <summary>
    /// Initializes a new instance of <see cref="GetLotRevenueHandler"/>.
    /// </summary>
    /// <param name="paymentRepository">Payment transaction repository.</param>
    /// <param name="walletRepository">Wallet repository for wallet refund attribution.</param>
    /// <param name="bookingGateway">Booking gRPC gateway for reservation and subscription references.</param>
    /// <param name="sessionGateway">Session gRPC gateway for parking session IDs.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="snapshotCache">Optional short-lived per-lot revenue snapshot cache.</param>
    public GetLotRevenueHandler(
        IPaymentRepository paymentRepository,
        IWalletRepository walletRepository,
        IBookingServiceGateway bookingGateway,
        ISessionGateway sessionGateway,
        ILogger<GetLotRevenueHandler> logger,
        ILotRevenueSnapshotCache? snapshotCache = null)
    {
        _paymentRepository = paymentRepository;
        _walletRepository = walletRepository;
        _bookingGateway = bookingGateway;
        _sessionGateway = sessionGateway;
        _logger = logger;
        _snapshotCache = snapshotCache;
    }

    /// <summary>
    /// Computes net revenue metrics and recent transactions for the requested parking lot.
    /// </summary>
    /// <param name="request">Query containing lot ID, optional UTC bounds, and recent payment limit.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Aggregated <see cref="LotRevenueResult"/>.</returns>
    public async Task<LotRevenueResult> Handle(GetLotRevenueQuery request, CancellationToken cancellationToken)
    {
        var canUseCache = _snapshotCache != null && (request.ExtraReferenceIds == null || request.ExtraReferenceIds.Count == 0);
        LotRevenueSnapshot collectedSnapshot;
        if (canUseCache && _snapshotCache!.TryGet(request.ParkingLotId, out var cachedSnapshot))
        {
            collectedSnapshot = cachedSnapshot;
        }
        else
        {
            var (payments, years, months) = await LotRevenueCollector.CollectAsync(
                request.ParkingLotId,
                request.ExtraReferenceIds,
                _paymentRepository,
                _walletRepository,
                _bookingGateway,
                _sessionGateway,
                _logger,
                cancellationToken);
            collectedSnapshot = new LotRevenueSnapshot(payments, years, months);
            if (canUseCache)
            {
                _snapshotCache!.Set(request.ParkingLotId, collectedSnapshot);
            }
        }

        var vnNow = DateTime.UtcNow.Add(LotRevenueCollector.VietnamOffset);
        var vnDayStartUtc = new DateTime(vnNow.Year, vnNow.Month, vnNow.Day, 0, 0, 0, DateTimeKind.Utc)
            .Subtract(LotRevenueCollector.VietnamOffset);
        var vnDayEndUtc = vnDayStartUtc.AddDays(1);
        var vnMonthStartUtc = new DateTime(vnNow.Year, vnNow.Month, 1, 0, 0, 0, DateTimeKind.Utc)
            .Subtract(LotRevenueCollector.VietnamOffset);
        var vnMonthEndUtc = new DateTime(vnNow.Year, vnNow.Month, 1, 0, 0, 0, DateTimeKind.Utc)
            .AddMonths(1)
            .Subtract(LotRevenueCollector.VietnamOffset);

        long totalRevenue = 0;
        long monthlyRevenue = 0;
        long dailyRevenue = 0;
        long rangeRevenue = 0;
        long totalRefunded = 0;

        var methodStats = new Dictionary<string, (long Amount, int Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (var canonical in LotRevenueCollector.CanonicalMethods)
        {
            methodStats[canonical] = (0L, 0);
        }

        var dailyStats = new Dictionary<DateOnly, (long NetRevenue, long RefundedAmount, int TransactionCount)>();
        var typeStats = new Dictionary<string, (long Amount, int Count)>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in collectedSnapshot.Payments)
        {
            var net = Math.Max(0L, item.Amount - item.RefundedAmount);
            totalRevenue += net;
            totalRefunded += item.RefundedAmount;

            if (item.PaidAtUtc >= vnMonthStartUtc && item.PaidAtUtc < vnMonthEndUtc)
                monthlyRevenue += net;
            if (item.PaidAtUtc >= vnDayStartUtc && item.PaidAtUtc < vnDayEndUtc)
                dailyRevenue += net;

            var inRange = (!request.FromUtc.HasValue || item.PaidAtUtc >= request.FromUtc.Value)
                && (!request.ToUtc.HasValue || item.PaidAtUtc < request.ToUtc.Value);
            if (inRange)
            {
                rangeRevenue += net;

                var vnDate = DateOnly.FromDateTime(item.PaidAtUtc.Add(LotRevenueCollector.VietnamOffset));
                var dayCurrent = dailyStats.GetValueOrDefault(vnDate);
                dailyStats[vnDate] = (
                    dayCurrent.NetRevenue + net,
                    dayCurrent.RefundedAmount + item.RefundedAmount,
                    dayCurrent.TransactionCount + 1);

                var typeKey = !string.IsNullOrWhiteSpace(item.TransactionType)
                    ? item.TransactionType
                    : item.PaymentType;
                var typeCurrent = typeStats.GetValueOrDefault(typeKey);
                typeStats[typeKey] = (typeCurrent.Amount + net, typeCurrent.Count + 1);
            }

            var current = methodStats.GetValueOrDefault(item.PaymentMethod);
            methodStats[item.PaymentMethod] = (current.Amount + net, current.Count + 1);
        }

        var breakdown = LotRevenueCollector.CanonicalMethods
            .Select(m => new PaymentMethodRevenueItem(m, methodStats[m].Amount, methodStats[m].Count))
            .Concat(methodStats
                .Where(kv => !LotRevenueCollector.CanonicalMethods.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) && kv.Value.Count > 0)
                .Select(kv => new PaymentMethodRevenueItem(kv.Key, kv.Value.Amount, kv.Value.Count)))
            .ToList();

        var dailyBreakdown = BuildDailyBreakdown(dailyStats, request.FromUtc, request.ToUtc);
        var byPaymentType = typeStats
            .Select(kv => new PaymentTypeRevenueItem(kv.Key, kv.Value.Amount, kv.Value.Count))
            .OrderByDescending(x => x.Amount)
            .ThenByDescending(x => x.Count)
            .ThenBy(x => x.PaymentType, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var limit = request.RecentLimit <= 0 ? 25 : Math.Min(request.RecentLimit, 200);
        var recent = collectedSnapshot.Payments
            .OrderByDescending(p => p.PaidAtUtc)
            .Take(limit)
            .ToList();

        return new LotRevenueResult(
            TotalRevenue: totalRevenue,
            MonthlyRevenue: monthlyRevenue,
            DailyRevenue: dailyRevenue,
            RangeRevenue: rangeRevenue,
            TotalRefunded: totalRefunded,
            TotalTransactions: collectedSnapshot.Payments.Count,
            ByMethod: breakdown,
            Payments: recent,
            AvailableYears: collectedSnapshot.AvailableYears,
            AvailableMonths: collectedSnapshot.AvailableMonths,
            DailyBreakdown: dailyBreakdown,
            ByPaymentType: byPaymentType);
    }

    /// <summary>
    /// Builds an ordered list of daily revenue points in Vietnam time (UTC+7), filling zero-revenue dates when the queried span is within 92 days.
    /// </summary>
    /// <param name="dailyStats">Aggregated metrics keyed by Vietnam calendar date.</param>
    /// <param name="fromUtc">Optional inclusive lower UTC bound.</param>
    /// <param name="toUtc">Optional exclusive upper UTC bound.</param>
    /// <returns>Chronologically ordered list of <see cref="DailyRevenueItem"/> entries.</returns>
    private static IReadOnlyList<DailyRevenueItem> BuildDailyBreakdown(
        IReadOnlyDictionary<DateOnly, (long NetRevenue, long RefundedAmount, int TransactionCount)> dailyStats,
        DateTime? fromUtc,
        DateTime? toUtc)
    {
        if (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value < toUtc.Value)
        {
            var vnFrom = DateOnly.FromDateTime(DateTime.SpecifyKind(fromUtc.Value, DateTimeKind.Utc).Add(LotRevenueCollector.VietnamOffset));
            var vnTo = DateOnly.FromDateTime(DateTime.SpecifyKind(toUtc.Value.AddTicks(-1), DateTimeKind.Utc).Add(LotRevenueCollector.VietnamOffset));
            if (vnTo >= vnFrom && vnTo.DayNumber - vnFrom.DayNumber < 92)
            {
                var series = new List<DailyRevenueItem>(vnTo.DayNumber - vnFrom.DayNumber + 1);
                for (var day = vnFrom; day <= vnTo; day = day.AddDays(1))
                {
                    var entry = dailyStats.GetValueOrDefault(day);
                    series.Add(new DailyRevenueItem(day.ToString("yyyy-MM-dd"), entry.NetRevenue, entry.RefundedAmount, entry.TransactionCount));
                }
                return series;
            }
        }

        return dailyStats
            .OrderBy(kv => kv.Key)
            .Select(kv => new DailyRevenueItem(kv.Key.ToString("yyyy-MM-dd"), kv.Value.NetRevenue, kv.Value.RefundedAmount, kv.Value.TransactionCount))
            .ToList();
    }
}

/// <summary>
/// Shared helper that collects completed lot revenue payments, calculates refunds, and enriches vehicle/classification metadata.
/// </summary>
internal static class LotRevenueCollector
{
    internal static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    internal static readonly string[] CanonicalMethods =
    [
        nameof(PaymentMethod.Wallet),
        nameof(PaymentMethod.PayOs),
        nameof(PaymentMethod.Vnpay),
        nameof(PaymentMethod.Cash)
    ];

    private static readonly Regex VietnamesePlateRegex = new(
        @"\b\d{2}(?:[A-Z]{1,2}-|-[A-Z]{1,2}\d\s)(?:\d{3}\.\d{2}|\d{4,5})\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Collects all completed revenue payments for a parking lot along with refunded amounts, Vietnam-time years, and months.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="extraReferenceIds">Optional pre-supplied reference IDs.</param>
    /// <param name="paymentRepository">Payment transaction repository.</param>
    /// <param name="walletRepository">Wallet repository for wallet refund attribution.</param>
    /// <param name="bookingGateway">Booking gRPC gateway for reservation and subscription references.</param>
    /// <param name="sessionGateway">Session gRPC gateway for parking session IDs.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Collected payment records, distinct Vietnam calendar years, and distinct Vietnam months (<c>yyyy-MM</c>).</returns>
    internal static async Task<(IReadOnlyList<LotPaymentRecord> Payments, IReadOnlyList<int> AvailableYears, IReadOnlyList<string> AvailableMonths)> CollectAsync(
        Guid parkingLotId,
        IReadOnlyList<string>? extraReferenceIds,
        IPaymentRepository paymentRepository,
        IWalletRepository walletRepository,
        IBookingServiceGateway bookingGateway,
        ISessionGateway sessionGateway,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var referenceSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (extraReferenceIds != null)
        {
            foreach (var id in extraReferenceIds)
            {
                if (!string.IsNullOrWhiteSpace(id))
                    referenceSet.Add(id);
            }
        }

        var bookingTask = FetchSafeBookingDetailsAsync(parkingLotId, bookingGateway, logger, cancellationToken);
        var sessionTask = FetchSafeSessionDetailsAsync(parkingLotId, sessionGateway, logger, cancellationToken);
        await Task.WhenAll(bookingTask, sessionTask);

        var bookingByRef = new Dictionary<string, BookingOrderReferenceMetadata>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in bookingTask.Result)
        {
            if (string.IsNullOrWhiteSpace(item.ReferenceId))
                continue;

            referenceSet.Add(item.ReferenceId);
            bookingByRef[item.ReferenceId] = item;
        }

        var sessionByRef = new Dictionary<string, SessionReferenceMetadata>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in sessionTask.Result)
        {
            if (string.IsNullOrWhiteSpace(item.SessionId))
                continue;

            referenceSet.Add(item.SessionId);
            sessionByRef[item.SessionId] = item;
        }

        var payments = await paymentRepository.GetCompletedRevenuePaymentsForLotAsync(
            parkingLotId,
            referenceSet.ToList(),
            cancellationToken);

        var txnRefs = payments
            .Select(p => p.TransactionReference)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var walletRefunds = await walletRepository.GetRefundedAmountsByReferencesAsync(txnRefs, cancellationToken);
        var cashRefunds = await paymentRepository.GetRefundedAmountsByTransactionReferencesAsync(txnRefs, cancellationToken);

        var mappedPayments = new List<LotPaymentRecord>(payments.Count);
        var years = new SortedSet<int>();
        var months = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var p in payments)
        {
            var paidAtUtc = DateTime.SpecifyKind(p.PayDate ?? p.CreatedAt, DateTimeKind.Utc);
            var vnPaidAt = paidAtUtc + VietnamOffset;
            years.Add(vnPaidAt.Year);
            months.Add(vnPaidAt.ToString("yyyy-MM", CultureInfo.InvariantCulture));

            var gross = (long)Math.Round(p.Amount, 0, MidpointRounding.AwayFromZero);
            var refundRaw =
                (walletRefunds.TryGetValue(p.TransactionReference, out var wr) ? wr : 0L) +
                (cashRefunds.TryGetValue(p.TransactionReference, out var cr) ? cr : 0L);
            var refunded = Math.Min(Math.Max(gross, 0L), Math.Max(refundRaw, 0L));

            var (vehiclePlate, vehicleType, transactionType) = ResolveTransactionMetadata(p, bookingByRef, sessionByRef);

            mappedPayments.Add(new LotPaymentRecord(
                Id: p.Id,
                TransactionReference: p.TransactionReference,
                Amount: gross,
                RefundedAmount: refunded,
                PaymentMethod: p.PaymentMethod.ToString(),
                PaymentType: p.PaymentType.ToString(),
                OrderReferenceId: p.OrderReferenceId ?? string.Empty,
                PaidAtUtc: paidAtUtc,
                OrderInfo: p.OrderInfo,
                VehiclePlate: vehiclePlate,
                VehicleType: vehicleType,
                TransactionType: transactionType));
        }

        return (mappedPayments, years.ToList(), months.ToList());
    }

    /// <summary>
    /// Resolves vehicle plate, vehicle type, and transaction classification from upstream Booking/Session metadata or description fallback.
    /// </summary>
    /// <param name="p">Payment transaction entity.</param>
    /// <param name="bookingByRef">Booking metadata lookup keyed by reference ID.</param>
    /// <param name="sessionByRef">Session metadata lookup keyed by session ID.</param>
    /// <returns>Resolved tuple of plate, vehicle/engine type, and transaction type.</returns>
    private static (string VehiclePlate, string VehicleType, string TransactionType) ResolveTransactionMetadata(
        PaymentTransaction p,
        IReadOnlyDictionary<string, BookingOrderReferenceMetadata> bookingByRef,
        IReadOnlyDictionary<string, SessionReferenceMetadata> sessionByRef)
    {
        var orderRef = p.OrderReferenceId ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(orderRef) && bookingByRef.TryGetValue(orderRef, out var booking))
        {
            var plate = !string.IsNullOrWhiteSpace(booking.PlateNumber)
                ? booking.PlateNumber.Trim()
                : ExtractPlateFromOrderInfo(p.OrderInfo);
            var vehicleType = !string.IsNullOrWhiteSpace(booking.VehicleType)
                ? booking.VehicleType.Trim()
                : InferVehicleTypeFromOrderInfo(p.OrderInfo, plate);
            var txType = !string.IsNullOrWhiteSpace(booking.TransactionType)
                ? booking.TransactionType.Trim()
                : InferTransactionTypeFallback(p);
            return (plate, vehicleType, txType);
        }

        if (!string.IsNullOrWhiteSpace(orderRef) && sessionByRef.TryGetValue(orderRef, out var session))
        {
            var plate = !string.IsNullOrWhiteSpace(session.LicensePlate)
                ? session.LicensePlate.Trim()
                : ExtractPlateFromOrderInfo(p.OrderInfo);
            var vehicleType = !string.IsNullOrWhiteSpace(session.BodyType)
                ? session.BodyType.Trim()
                : !string.IsNullOrWhiteSpace(session.VehicleType)
                    ? session.VehicleType.Trim()
                    : InferVehicleTypeFromOrderInfo(p.OrderInfo, plate);

            var txType = p.PaymentType == PaymentType.DebtSettlement
                ? "DebtSettlement"
                : !session.EntryAutoAccepted || p.PaymentMethod == PaymentMethod.Cash
                    ? "ManualHourly"
                    : "HourlySession";
            return (plate, vehicleType, txType);
        }

        var fallbackPlate = ExtractPlateFromOrderInfo(p.OrderInfo);
        var fallbackVehicleType = InferVehicleTypeFromOrderInfo(p.OrderInfo, fallbackPlate);
        var fallbackTxType = InferTransactionTypeFallback(p);
        return (fallbackPlate, fallbackVehicleType, fallbackTxType);
    }

    /// <summary>
    /// Extracts an uppercase Vietnamese license plate from a free-text order description.
    /// </summary>
    /// <param name="orderInfo">Payment order description.</param>
    /// <returns>Normalized license plate string, or empty string if absent.</returns>
    private static string ExtractPlateFromOrderInfo(string? orderInfo)
    {
        if (string.IsNullOrWhiteSpace(orderInfo))
            return string.Empty;

        var match = VietnamesePlateRegex.Match(orderInfo);
        return match.Success ? match.Value.Trim().ToUpperInvariant() : string.Empty;
    }

    /// <summary>
    /// Infers normalized vehicle/engine type code from order text when upstream metadata is absent.
    /// </summary>
    /// <param name="orderInfo">Payment order description.</param>
    /// <param name="resolvedPlate">Previously resolved license plate.</param>
    /// <returns>Normalized vehicle type code, or empty string.</returns>
    private static string InferVehicleTypeFromOrderInfo(string? orderInfo, string resolvedPlate)
    {
        if (!string.IsNullOrWhiteSpace(orderInfo))
        {
            if (orderInfo.Contains("(điện)", StringComparison.OrdinalIgnoreCase)
                || orderInfo.Contains("(ev)", StringComparison.OrdinalIgnoreCase)
                || orderInfo.Contains("ô tô điện", StringComparison.OrdinalIgnoreCase)
                || orderInfo.Contains("xe điện", StringComparison.OrdinalIgnoreCase))
            {
                return "ev";
            }

            if (orderInfo.Contains("hybrid", StringComparison.OrdinalIgnoreCase))
            {
                return "hybrid";
            }

            if (orderInfo.Contains("(xăng)", StringComparison.OrdinalIgnoreCase)
                || orderInfo.Contains("xe xăng", StringComparison.OrdinalIgnoreCase))
            {
                return "gas/oil";
            }

            if (orderInfo.Contains("suv", StringComparison.OrdinalIgnoreCase))
            {
                return "suv";
            }

            if (orderInfo.Contains("sedan", StringComparison.OrdinalIgnoreCase))
            {
                return "sedan";
            }

            if (orderInfo.Contains("xe máy", StringComparison.OrdinalIgnoreCase))
            {
                return "motorbike";
            }

            if (orderInfo.Contains("ô tô", StringComparison.OrdinalIgnoreCase))
            {
                return "Car";
            }
        }

        return string.IsNullOrWhiteSpace(resolvedPlate) ? string.Empty : "Car";
    }

    /// <summary>
    /// Derives detailed transaction classification from payment enums and description text.
    /// </summary>
    /// <param name="p">Payment transaction entity.</param>
    /// <returns>Transaction classification code.</returns>
    private static string InferTransactionTypeFallback(PaymentTransaction p)
    {
        var info = p.OrderInfo ?? string.Empty;

        return p.PaymentType switch
        {
            PaymentType.MonthlySubscription => info.Contains("gia hạn", StringComparison.OrdinalIgnoreCase)
                ? "MonthlyRenewal"
                : "MonthlySubscription",
            PaymentType.BookingDeposit => info.Contains("tháng", StringComparison.OrdinalIgnoreCase)
                ? "MonthlyBooking"
                : "HourlyBooking",
            PaymentType.DebtSettlement => "DebtSettlement",
            PaymentType.SessionFee => info.Contains("qua đêm", StringComparison.OrdinalIgnoreCase)
                ? "OvernightSession"
                : p.PaymentMethod == PaymentMethod.Cash
                    || info.Contains("thủ công", StringComparison.OrdinalIgnoreCase)
                    || info.Contains("nhập tay", StringComparison.OrdinalIgnoreCase)
                    || info.Contains("tại cổng", StringComparison.OrdinalIgnoreCase)
                    || info.Contains("tại quầy", StringComparison.OrdinalIgnoreCase)
                    ? "ManualHourly"
                    : "HourlySession",
            _ => p.PaymentType.ToString(),
        };
    }

    /// <summary>
    /// Safely collects Booking/Subscription reference metadata for a lot while isolating non-cancellation failures.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="bookingGateway">Booking gRPC gateway.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Collection of booking order metadata records.</returns>
    private static async Task<IReadOnlyList<BookingOrderReferenceMetadata>> FetchSafeBookingDetailsAsync(
        Guid parkingLotId,
        IBookingServiceGateway bookingGateway,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            var details = await bookingGateway.GetLotOrderReferenceDetailsAsync(parkingLotId, cancellationToken);
            if (details is { Count: > 0 })
                return details;

            var legacyIds = await bookingGateway.GetLotOrderReferencesAsync(parkingLotId, cancellationToken);
            if (legacyIds is { Count: > 0 })
            {
                return legacyIds
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Select(id => new BookingOrderReferenceMetadata(id, string.Empty, string.Empty, string.Empty))
                    .ToList();
            }

            return Array.Empty<BookingOrderReferenceMetadata>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to collect Booking references for lot {LotId}; continuing with Session and LotId attributions.", parkingLotId);
            return Array.Empty<BookingOrderReferenceMetadata>();
        }
    }

    /// <summary>
    /// Safely collects Session reference metadata for a lot while isolating non-cancellation failures.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="sessionGateway">Session gRPC gateway.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Collection of session metadata records.</returns>
    private static async Task<IReadOnlyList<SessionReferenceMetadata>> FetchSafeSessionDetailsAsync(
        Guid parkingLotId,
        ISessionGateway sessionGateway,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            var details = await sessionGateway.GetLotSessionDetailsAsync(parkingLotId, cancellationToken);
            if (details is { Count: > 0 })
                return details;

            var legacyIds = await sessionGateway.GetLotSessionIdsAsync(parkingLotId, cancellationToken);
            if (legacyIds is { Count: > 0 })
            {
                return legacyIds
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Select(id => new SessionReferenceMetadata(id, string.Empty, string.Empty, null, true, false))
                    .ToList();
            }

            return Array.Empty<SessionReferenceMetadata>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to collect Session IDs for lot {LotId}; continuing with Booking and LotId attributions.", parkingLotId);
            return Array.Empty<SessionReferenceMetadata>();
        }
    }
}
