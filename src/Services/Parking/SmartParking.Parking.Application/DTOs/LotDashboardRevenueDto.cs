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
public sealed record DashboardRevenueDto(
    long TotalRevenue,
    long MonthlyRevenue,
    long DailyRevenue,
    long RangeRevenue,
    long TotalRefunded,
    int TotalTransactions,
    IReadOnlyList<RevenueByMethodDto> ByMethod,
    IReadOnlyList<DashboardPaymentItemDto> RecentPayments);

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
