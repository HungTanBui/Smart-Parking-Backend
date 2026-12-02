namespace SmartParking.Parking.Application.DTOs;

/// <summary>
/// Revenue summary, method breakdown, and recent transactions for a parking lot dashboard.
/// </summary>
/// <param name="TotalRevenue">All-time net completed revenue in VND after refunds.</param>
/// <param name="MonthlyRevenue">Current Vietnam calendar month net revenue in VND.</param>
/// <param name="DailyRevenue">Current Vietnam calendar day net revenue in VND.</param>
/// <param name="RangeRevenue">Net revenue in VND within the queried date range.</param>
/// <param name="TotalRefunded">All-time total refunded amount in VND.</param>
/// <param name="TotalTransactions">Number of completed revenue transactions attributed to this lot.</param>
/// <param name="ByMethod">Net revenue and transaction count grouped by payment method.</param>
/// <param name="RecentPayments">Most recent completed payment items ordered newest first.</param>
/// <param name="AvailableYears">Distinct Vietnam calendar years having completed revenue transactions.</param>
/// <param name="AvailableMonths">Distinct Vietnam calendar months (<c>yyyy-MM</c>) having completed revenue transactions.</param>
/// <param name="DailyBreakdown">Daily net revenue, refunds, and transaction counts within the queried Vietnam-date range.</param>
/// <param name="ByPaymentType">Net revenue and transaction counts grouped by detailed transaction/service type.</param>
public sealed record DashboardRevenueDto(
    long TotalRevenue,
    long MonthlyRevenue,
    long DailyRevenue,
    long RangeRevenue,
    long TotalRefunded,
    int TotalTransactions,
    IReadOnlyList<RevenueByMethodDto> ByMethod,
    IReadOnlyList<DashboardPaymentItemDto> RecentPayments,
    IReadOnlyList<int>? AvailableYears = null,
    IReadOnlyList<string>? AvailableMonths = null,
    IReadOnlyList<DailyRevenueDto>? DailyBreakdown = null,
    IReadOnlyList<RevenueByTypeDto>? ByPaymentType = null);

/// <summary>
/// Net revenue, refunded amount, and transaction count for one Vietnam calendar day.
/// </summary>
/// <param name="Date">Vietnam calendar date formatted as yyyy-MM-dd.</param>
/// <param name="NetRevenue">Net completed revenue in VND after refunds.</param>
/// <param name="RefundedAmount">Total refunded amount in VND.</param>
/// <param name="TransactionCount">Number of completed revenue transactions on that day.</param>
public sealed record DailyRevenueDto(
    string Date,
    long NetRevenue,
    long RefundedAmount,
    int TransactionCount);

/// <summary>
/// Net revenue and transaction count grouped by service/transaction type.
/// </summary>
/// <param name="PaymentType">Transaction/service type code.</param>
/// <param name="Amount">Net revenue amount in VND.</param>
/// <param name="Count">Completed transaction count.</param>
public sealed record RevenueByTypeDto(
    string PaymentType,
    long Amount,
    int Count);

/// <summary>
/// Period-scoped revenue report payload returned by Payment Service for Excel export.
/// </summary>
/// <param name="GrossRevenue">Gross completed payment amount in VND.</param>
/// <param name="TotalRefunded">Total refunded amount in VND.</param>
/// <param name="NetRevenue">Net revenue in VND (<paramref name="GrossRevenue"/> minus <paramref name="TotalRefunded"/>).</param>
/// <param name="TotalTransactions">Completed revenue transaction count within the period.</param>
/// <param name="AvailableYears">Distinct Vietnam calendar years with revenue data across all time.</param>
/// <param name="ByMethod">Period-scoped revenue breakdown by payment method.</param>
/// <param name="ByTransactionType">Period-scoped revenue breakdown by detailed transaction classification.</param>
/// <param name="Payments">Full list of completed payment items within the period ordered newest first.</param>
/// <param name="AvailableMonths">Distinct Vietnam calendar months (<c>yyyy-MM</c>) with revenue data across all time.</param>
public sealed record LotRevenueReportDto(
    long GrossRevenue,
    long TotalRefunded,
    long NetRevenue,
    int TotalTransactions,
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<ReportMethodRevenueDto> ByMethod,
    IReadOnlyList<ReportTransactionTypeRevenueDto> ByTransactionType,
    IReadOnlyList<DashboardPaymentItemDto> Payments,
    IReadOnlyList<string>? AvailableMonths = null);

/// <summary>
/// Available calendar years and months with recorded activity/revenue for Manager Dashboard export filters.
/// </summary>
/// <param name="AvailableYears">Distinct Vietnam calendar years ordered newest first.</param>
/// <param name="AvailableMonths">Distinct Vietnam calendar months (<c>yyyy-MM</c>) ordered newest first.</param>
public sealed record LotDashboardExportOptionsDto(
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<string> AvailableMonths);

/// <summary>
/// Period-scoped payment method breakdown row for Excel reporting.
/// </summary>
/// <param name="Method">Payment method name.</param>
/// <param name="GrossAmount">Gross revenue amount in VND.</param>
/// <param name="RefundedAmount">Total refunded amount in VND.</param>
/// <param name="NetAmount">Net revenue amount in VND.</param>
/// <param name="Count">Transaction count.</param>
public sealed record ReportMethodRevenueDto(
    string Method,
    long GrossAmount,
    long RefundedAmount,
    long NetAmount,
    int Count);

/// <summary>
/// Period-scoped detailed transaction type breakdown row for Excel reporting.
/// </summary>
/// <param name="TransactionType">Transaction classification code.</param>
/// <param name="GrossAmount">Gross revenue amount in VND.</param>
/// <param name="RefundedAmount">Total refunded amount in VND.</param>
/// <param name="NetAmount">Net revenue amount in VND.</param>
/// <param name="Count">Transaction count.</param>
public sealed record ReportTransactionTypeRevenueDto(
    string TransactionType,
    long GrossAmount,
    long RefundedAmount,
    long NetAmount,
    int Count);

/// <summary>
/// Net revenue and transaction count for a single payment method.
/// </summary>
/// <param name="Method">Payment method name (e.g. Wallet, PayOs, Vnpay, Cash).</param>
/// <param name="Amount">Net revenue amount in VND.</param>
/// <param name="Count">Completed transaction count.</param>
public sealed record RevenueByMethodDto(
    string Method,
    long Amount,
    int Count);

/// <summary>
/// Individual payment item surfaced in the Manager Dashboard revenue card.
/// </summary>
/// <param name="Id">Payment transaction ID.</param>
/// <param name="TransactionReference">Transaction reference code.</param>
/// <param name="Amount">Gross paid amount in VND.</param>
/// <param name="RefundedAmount">Total refunded amount deducted from this transaction in VND.</param>
/// <param name="PaymentMethod">Payment method name.</param>
/// <param name="PaymentType">Payment type name.</param>
/// <param name="OrderReferenceId">Linked booking, subscription, or session ID.</param>
/// <param name="PaidAtUtc">Payment settlement timestamp in UTC.</param>
/// <param name="OrderInfo">Human-readable payment note.</param>
/// <param name="VehiclePlate">Resolved vehicle license plate associated with the transaction.</param>
/// <param name="VehicleType">Resolved vehicle category or engine type code.</param>
/// <param name="TransactionType">Detailed transaction classification (hourly session, manual input, hourly/monthly booking, monthly subscription/renewal, debt settlement).</param>
public sealed record DashboardPaymentItemDto(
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
