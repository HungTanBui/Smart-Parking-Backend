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
public sealed record LotRevenueResult(
    long TotalRevenue,
    long MonthlyRevenue,
    long DailyRevenue,
    long RangeRevenue,
    long TotalRefunded,
    int TotalTransactions,
    IReadOnlyList<PaymentMethodRevenueItem> ByMethod,
    IReadOnlyList<LotPaymentRecord> Payments);

/// <summary>
/// Net revenue and transaction count grouped by a single payment method.
/// </summary>
/// <param name="Method">Payment method name (e.g. Cash, Wallet, PayOs, Vnpay).</param>
/// <param name="Amount">Net revenue amount in VND.</param>
/// <param name="Count">Number of completed transactions using this method.</param>
public sealed record PaymentMethodRevenueItem(string Method, long Amount, int Count);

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
