using MediatR;

namespace SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;

/// <summary>
/// Query to compute net lot revenue, method breakdown, and recent payments for a parking lot.
/// </summary>
/// <param name="ParkingLotId">Target parking lot identifier.</param>
/// <param name="FromUtc">Optional inclusive lower UTC bound for the range revenue metric.</param>
/// <param name="ToUtc">Optional exclusive/inclusive upper UTC bound for the range revenue metric.</param>
/// <param name="RecentLimit">Maximum number of recent payment rows to return.</param>
/// <param name="ExtraReferenceIds">Optional pre-supplied order reference IDs (bookings, subscriptions, sessions).</param>
public sealed record GetLotRevenueQuery(
    Guid ParkingLotId,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    int RecentLimit = 25,
    IReadOnlyList<string>? ExtraReferenceIds = null) : IRequest<LotRevenueResult>;

/// <summary>
/// Query to compute period-scoped revenue breakdowns and full payment ledger for Excel export.
/// </summary>
/// <param name="ParkingLotId">Target parking lot identifier.</param>
/// <param name="FromUtc">Optional inclusive lower UTC bound; <c>null</c> includes all history.</param>
/// <param name="ToUtc">Optional exclusive upper UTC bound; <c>null</c> includes up to now.</param>
/// <param name="ExtraReferenceIds">Optional pre-supplied order reference IDs (bookings, subscriptions, sessions).</param>
public sealed record GetLotRevenueReportQuery(
    Guid ParkingLotId,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    IReadOnlyList<string>? ExtraReferenceIds = null) : IRequest<LotRevenueReportResult>;

/// <summary>
/// Aggregated revenue metrics and recent payment items for a single parking lot.
/// </summary>
/// <param name="TotalRevenue">All-time net completed revenue in VND after refunds.</param>
/// <param name="MonthlyRevenue">Current Vietnam calendar month net revenue in VND.</param>
/// <param name="DailyRevenue">Current Vietnam calendar day net revenue in VND.</param>
/// <param name="RangeRevenue">Net revenue in VND within the requested date range (equals total when no bounds given).</param>
/// <param name="TotalRefunded">All-time total refunded amount in VND across Wallet and Cash refunds.</param>
/// <param name="TotalTransactions">Total number of completed revenue transactions matched to the lot.</param>
/// <param name="ByMethod">Breakdown of net revenue and count per payment method.</param>
/// <param name="Payments">Recent completed payment rows ordered newest first.</param>
/// <param name="AvailableYears">Distinct Vietnam calendar years having completed revenue transactions.</param>
/// <param name="AvailableMonths">Distinct Vietnam calendar months (<c>yyyy-MM</c>) having completed revenue transactions.</param>
/// <param name="DailyBreakdown">Daily net revenue, refund, and transaction count breakdown in Vietnam time for the queried range.</param>
/// <param name="ByPaymentType">Breakdown of net revenue and transaction count grouped by service/transaction type for the queried range.</param>
public sealed record LotRevenueResult(
    long TotalRevenue,
    long MonthlyRevenue,
    long DailyRevenue,
    long RangeRevenue,
    long TotalRefunded,
    int TotalTransactions,
    IReadOnlyList<PaymentMethodRevenueItem> ByMethod,
    IReadOnlyList<LotPaymentRecord> Payments,
    IReadOnlyList<int>? AvailableYears = null,
    IReadOnlyList<string>? AvailableMonths = null,
    IReadOnlyList<DailyRevenueItem>? DailyBreakdown = null,
    IReadOnlyList<PaymentTypeRevenueItem>? ByPaymentType = null);

/// <summary>
/// Net revenue, refund total, and transaction count aggregated for a single Vietnam calendar date.
/// </summary>
/// <param name="Date">Vietnam calendar date formatted as yyyy-MM-dd.</param>
/// <param name="NetRevenue">Net completed revenue in VND after deducting refunds.</param>
/// <param name="RefundedAmount">Total refunded amount in VND on that date.</param>
/// <param name="TransactionCount">Number of completed transactions on that date.</param>
public sealed record DailyRevenueItem(string Date, long NetRevenue, long RefundedAmount, int TransactionCount);

/// <summary>
/// Net revenue and transaction count grouped by detailed service or transaction classification.
/// </summary>
/// <param name="PaymentType">Transaction/service type code (e.g. HourlySession, HourlyBooking, MonthlySubscription, DebtSettlement).</param>
/// <param name="Amount">Net revenue amount in VND.</param>
/// <param name="Count">Completed transaction count.</param>
public sealed record PaymentTypeRevenueItem(string PaymentType, long Amount, int Count);

/// <summary>
/// Period-scoped lot revenue report result without the 200-transaction recent cap.
/// </summary>
/// <param name="GrossRevenue">Gross completed payment amount in VND within the queried period.</param>
/// <param name="TotalRefunded">Total refunded amount in VND within the queried period.</param>
/// <param name="NetRevenue">Net revenue in VND (<paramref name="GrossRevenue"/> minus <paramref name="TotalRefunded"/>).</param>
/// <param name="TotalTransactions">Completed revenue transaction count within the queried period.</param>
/// <param name="AvailableYears">Distinct Vietnam calendar years having completed revenue across all time.</param>
/// <param name="ByMethod">Period-scoped revenue breakdown by payment method.</param>
/// <param name="ByTransactionType">Period-scoped revenue breakdown by detailed transaction type.</param>
/// <param name="Payments">All completed payments within the queried period ordered newest first.</param>
/// <param name="AvailableMonths">Distinct Vietnam calendar months (<c>yyyy-MM</c>) having completed revenue across all time.</param>
public sealed record LotRevenueReportResult(
    long GrossRevenue,
    long TotalRefunded,
    long NetRevenue,
    int TotalTransactions,
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<ReportMethodBreakdown> ByMethod,
    IReadOnlyList<ReportTransactionTypeBreakdown> ByTransactionType,
    IReadOnlyList<LotPaymentRecord> Payments,
    IReadOnlyList<string>? AvailableMonths = null);

/// <summary>
/// Net revenue and transaction count grouped by a single payment method.
/// </summary>
/// <param name="Method">Payment method name (e.g. Cash, Wallet, PayOs, Vnpay).</param>
/// <param name="Amount">Net revenue amount in VND.</param>
/// <param name="Count">Number of completed transactions using this method.</param>
public sealed record PaymentMethodRevenueItem(string Method, long Amount, int Count);

/// <summary>
/// Period-scoped gross, refunded, net, and count breakdown for a payment method.
/// </summary>
/// <param name="Method">Payment method name.</param>
/// <param name="GrossAmount">Gross paid amount in VND.</param>
/// <param name="RefundedAmount">Total refunded amount in VND.</param>
/// <param name="NetAmount">Net revenue amount in VND.</param>
/// <param name="Count">Transaction count.</param>
public sealed record ReportMethodBreakdown(
    string Method,
    long GrossAmount,
    long RefundedAmount,
    long NetAmount,
    int Count);

/// <summary>
/// Period-scoped gross, refunded, net, and count breakdown for a detailed transaction classification.
/// </summary>
/// <param name="TransactionType">Detailed transaction classification code.</param>
/// <param name="GrossAmount">Gross paid amount in VND.</param>
/// <param name="RefundedAmount">Total refunded amount in VND.</param>
/// <param name="NetAmount">Net revenue amount in VND.</param>
/// <param name="Count">Transaction count.</param>
public sealed record ReportTransactionTypeBreakdown(
    string TransactionType,
    long GrossAmount,
    long RefundedAmount,
    long NetAmount,
    int Count);

/// <summary>
/// Individual completed payment record attributed to a parking lot.
/// </summary>
/// <param name="Id">Payment transaction ID.</param>
/// <param name="TransactionReference">Unique gateway/internal transaction reference.</param>
/// <param name="Amount">Gross paid amount in VND.</param>
/// <param name="RefundedAmount">Refunded amount deducted from this transaction in VND.</param>
/// <param name="PaymentMethod">Payment method name.</param>
/// <param name="PaymentType">Payment type name.</param>
/// <param name="OrderReferenceId">Linked booking, subscription, or session ID.</param>
/// <param name="PaidAtUtc">Payment settlement timestamp in UTC.</param>
/// <param name="OrderInfo">Payment description or note.</param>
/// <param name="VehiclePlate">Resolved vehicle license plate associated with the transaction.</param>
/// <param name="VehicleType">Resolved vehicle category or engine type code.</param>
/// <param name="TransactionType">Detailed transaction classification (hourly session, manual input, hourly/monthly booking, monthly subscription/renewal, debt settlement).</param>
public sealed record LotPaymentRecord(
    Guid Id,
    string TransactionReference,
    long Amount,
    long RefundedAmount,
    string PaymentMethod,
    string PaymentType,
    string OrderReferenceId,
    DateTime PaidAtUtc,
    string OrderInfo,
    string VehiclePlate = "",
    string VehicleType = "",
    string TransactionType = "");
