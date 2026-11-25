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
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private static readonly Regex VietnamesePlateRegex = new(
        @"\b\d{2}(?:[A-Z]{1,2}-|-[A-Z]{1,2}\d\s)(?:\d{3}\.\d{2}|\d{4,5})\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);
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

        var bookingTask = FetchSafeBookingDetailsAsync(request.ParkingLotId, cancellationToken);
        var sessionTask = FetchSafeSessionDetailsAsync(request.ParkingLotId, cancellationToken);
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

            var (vehiclePlate, vehicleType, transactionType) = ResolveTransactionMetadata(p, bookingByRef, sessionByRef);

            mappedPayments.Add(new LotPaymentRecord(
                Id: p.Id,
                TransactionReference: p.TransactionReference,
                Amount: gross,
                RefundedAmount: refunded,
                PaymentMethod: methodKey,
                PaymentType: p.PaymentType.ToString(),
                OrderReferenceId: p.OrderReferenceId ?? string.Empty,
                PaidAtUtc: paidAtUtc,
                OrderInfo: p.OrderInfo,
                VehiclePlate: vehiclePlate,
                VehicleType: vehicleType,
                TransactionType: transactionType));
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
    /// Resolves vehicle plate, vehicle/engine type, and detailed transaction type from Booking/Session metadata,
    /// falling back to parsing <see cref="PaymentTransaction.OrderInfo"/> when upstream details are unavailable.
    /// </summary>
    /// <param name="p">Completed payment transaction entity.</param>
    /// <param name="bookingByRef">Booking/subscription reference lookup keyed by order reference ID.</param>
    /// <param name="sessionByRef">Parking session reference lookup keyed by session ID.</param>
    /// <returns>Tuple of resolved license plate, vehicle/engine type, and classified transaction type.</returns>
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
    /// Extracts a normalized Vietnamese license plate from a free-text payment description when structured metadata is absent.
    /// </summary>
    /// <param name="orderInfo">Payment order description.</param>
    /// <returns>Uppercase license plate string, or empty string if none matched.</returns>
    private static string ExtractPlateFromOrderInfo(string? orderInfo)
    {
        if (string.IsNullOrWhiteSpace(orderInfo))
            return string.Empty;

        var match = VietnamesePlateRegex.Match(orderInfo);
        return match.Success ? match.Value.Trim().ToUpperInvariant() : string.Empty;
    }

    /// <summary>
    /// Infers vehicle/engine type code from payment description text when Booking/Session metadata is absent.
    /// </summary>
    /// <param name="orderInfo">Payment order description.</param>
    /// <param name="resolvedPlate">Previously resolved license plate, used to default recognized car plates to <c>Car</c>.</param>
    /// <returns>Normalized vehicle/engine type code (e.g. <c>ev</c>, <c>hybrid</c>, <c>gas/oil</c>, <c>Car</c>) or empty string.</returns>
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
    /// Derives a detailed transaction type code from <see cref="PaymentTransaction.PaymentType"/>,
    /// <see cref="PaymentTransaction.PaymentMethod"/>, and <see cref="PaymentTransaction.OrderInfo"/>.
    /// </summary>
    /// <param name="p">Completed payment transaction entity.</param>
    /// <returns>Normalized transaction type code such as <c>HourlyBooking</c>, <c>ManualHourly</c>, or <c>MonthlyRenewal</c>.</returns>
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
    /// Safely fetches Booking order reference details for a lot, logging and isolating non-cancellation failures.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Booking/subscription reference details, or empty on non-cancellation error.</returns>
    private async Task<IReadOnlyList<BookingOrderReferenceMetadata>> FetchSafeBookingDetailsAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        try
        {
            var details = await _bookingGateway.GetLotOrderReferenceDetailsAsync(parkingLotId, cancellationToken);
            if (details is { Count: > 0 })
                return details;

            var legacyIds = await _bookingGateway.GetLotOrderReferencesAsync(parkingLotId, cancellationToken);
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
            _logger.LogWarning(ex, "Failed to collect Booking references for lot {LotId}; continuing with Session and LotId attributions.", parkingLotId);
            return Array.Empty<BookingOrderReferenceMetadata>();
        }
    }

    /// <summary>
    /// Safely fetches Session reference details for a lot, logging and isolating non-cancellation failures.
    /// </summary>
    /// <param name="parkingLotId">Target parking lot ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Session reference details, or empty on non-cancellation error.</returns>
    private async Task<IReadOnlyList<SessionReferenceMetadata>> FetchSafeSessionDetailsAsync(
        Guid parkingLotId,
        CancellationToken cancellationToken)
    {
        try
        {
            var details = await _sessionGateway.GetLotSessionDetailsAsync(parkingLotId, cancellationToken);
            if (details is { Count: > 0 })
                return details;

            var legacyIds = await _sessionGateway.GetLotSessionIdsAsync(parkingLotId, cancellationToken);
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
            _logger.LogWarning(ex, "Failed to collect Session IDs for lot {LotId}; continuing with Booking and LotId attributions.", parkingLotId);
            return Array.Empty<SessionReferenceMetadata>();
        }
    }
}
