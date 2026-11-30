using SmartParking.Parking.Application.DTOs;

namespace SmartParking.Parking.Application.Interfaces;

/// <summary>
/// Generates formatted Excel (<c>.xlsx</c>) workbooks for the Manager Dashboard report export.
/// </summary>
public interface IDashboardExcelExporter
{
    /// <summary>
    /// Builds a styled multi-sheet Excel workbook from aggregated parking lot report data.
    /// </summary>
    /// <param name="report">Normalized report model covering overview and per-period sections.</param>
    /// <returns>Binary <c>.xlsx</c> workbook payload.</returns>
    byte[] BuildWorkbook(LotDashboardReportModel report);
}

/// <summary>
/// Binary Excel file result returned by <see cref="Features.Dashboard.ExportLotDashboardReportHandler"/>.
/// </summary>
/// <param name="FileName">Sanitized ASCII download file name ending with <c>.xlsx</c>.</param>
/// <param name="Content">Generated Excel workbook bytes.</param>
public sealed record ReportExportResult(string FileName, byte[] Content);

/// <summary>
/// Complete report payload passed to <see cref="IDashboardExcelExporter"/> for rendering.
/// </summary>
/// <param name="LotId">Parking lot identifier.</param>
/// <param name="LotName">Display name of the parking lot.</param>
/// <param name="LotStatus">Current lot status code.</param>
/// <param name="Scope">Export scope: <c>all</c>, <c>year</c>, or <c>month</c>.</param>
/// <param name="Year">Selected year when scope is <c>year</c> or <c>month</c>.</param>
/// <param name="Month">Selected month (1–12) when scope is <c>month</c>.</param>
/// <param name="ExportedAtUtc">UTC timestamp when the report was generated.</param>
/// <param name="RevenueAvailable">Whether Payment Service returned revenue data.</param>
/// <param name="CurrentPricing">Current active tariff reference snapshot.</param>
/// <param name="Overview">All-time executive overview (populated for <c>all</c> scope).</param>
/// <param name="Sections">Per-year or single-month report sections rendered into dedicated report and transaction sheets.</param>
public sealed record LotDashboardReportModel(
    Guid LotId,
    string LotName,
    string LotStatus,
    string Scope,
    int? Year,
    int? Month,
    DateTime ExportedAtUtc,
    bool RevenueAvailable,
    ReportPricingPolicyDto? CurrentPricing,
    ReportPeriodSection? Overview,
    IReadOnlyList<ReportPeriodSection> Sections);

/// <summary>
/// Full tariff snapshot for a single <c>LotPricingPolicy</c> version active during an exported period.
/// </summary>
/// <param name="Version">Tariff version number.</param>
/// <param name="EffectiveFromUtc">UTC timestamp when this tariff version began taking effect.</param>
/// <param name="EffectiveUntilUtc">UTC timestamp when superseded by a newer tariff version, or <c>null</c> if still active.</param>
/// <param name="GraceMinutes">Free grace stay threshold in minutes.</param>
/// <param name="RoundingMinutes">Billing time rounding step in minutes.</param>
/// <param name="FirstBlockMinutes">Duration of the initial billing block in minutes.</param>
/// <param name="FirstBlockPrice">Fee in VND for the initial billing block.</param>
/// <param name="HourlyPrice">Hourly rate in VND after the first block within the first 24 hours.</param>
/// <param name="ExtendedBlockMinutes">Duration of each billing block beyond 24 hours in minutes.</param>
/// <param name="ExtendedBlockPrice">Fee in VND per extended billing block beyond 24 hours.</param>
/// <param name="OvernightFee">Flat overnight parking fee in VND.</param>
/// <param name="OvernightStart">Vietnam local start time of the overnight window.</param>
/// <param name="OvernightEnd">Vietnam local end time of the overnight window.</param>
/// <param name="MonthlyFee">Monthly subscription fee in VND.</param>
/// <param name="PeakMultiplier">Dynamic multiplier applied during peak windows.</param>
/// <param name="PeakScheduleSummary">Human-readable summary of weekly or legacy peak windows in Vietnam local time.</param>
/// <param name="MaxDynamicMultiplier">Maximum cap on dynamic pricing multipliers.</param>
public sealed record ReportPricingPolicyDto(
    int Version,
    DateTime EffectiveFromUtc,
    DateTime? EffectiveUntilUtc,
    int GraceMinutes,
    int RoundingMinutes,
    int FirstBlockMinutes,
    long FirstBlockPrice,
    long HourlyPrice,
    int ExtendedBlockMinutes,
    long ExtendedBlockPrice,
    long OvernightFee,
    TimeOnly OvernightStart,
    TimeOnly OvernightEnd,
    long MonthlyFee,
    decimal PeakMultiplier,
    string PeakScheduleSummary,
    decimal MaxDynamicMultiplier);

/// <summary>
/// Aggregated KPIs, monthly performance rows, payment breakdowns, pricing versions, and full transactions for a report sheet pair.
/// </summary>
/// <param name="Key">Short identifier used for sheet naming (e.g. <c>2026</c>, <c>09-2026</c>, <c>all</c>).</param>
/// <param name="ReportSheetName">Excel worksheet name for the executive summary report (<= 31 chars).</param>
/// <param name="TransactionsSheetName">Excel worksheet name for the split transaction ledger (<= 31 chars, optional on overview).</param>
/// <param name="PeriodLabel">Human-readable period description in Vietnamese (UTC+7).</param>
/// <param name="CheckIns">Total check-ins during the section period.</param>
/// <param name="CheckOuts">Total check-outs during the section period.</param>
/// <param name="PeakHour">Most frequent check-in hour (0–23 VN) during the period, or <c>null</c>.</param>
/// <param name="PeakHourCheckIns">Check-in count observed at <paramref name="PeakHour"/>.</param>
/// <param name="AverageParkingMinutes">Average stay duration in minutes, or <c>null</c> when insufficient paired check-in/out events.</param>
/// <param name="GrossRevenue">Gross completed revenue in VND.</param>
/// <param name="TotalRefunded">Total refunded amount in VND.</param>
/// <param name="NetRevenue">Net completed revenue in VND (<paramref name="GrossRevenue"/> - <paramref name="TotalRefunded"/>).</param>
/// <param name="TotalTransactions">Number of completed revenue transactions in this section.</param>
/// <param name="MonthlyRows">Monthly breakdown rows (12 months for annual sheets; 1 summary row for single-month sheet).</param>
/// <param name="ByMethod">Revenue breakdown grouped by payment method.</param>
/// <param name="ByTransactionType">Revenue breakdown grouped by consolidated transaction type.</param>
/// <param name="Transactions">All completed payments belonging to this section ordered newest first.</param>
/// <param name="PricingVersions">All tariff versions active at any time during this section's reporting period, ordered oldest first.</param>
public sealed record ReportPeriodSection(
    string Key,
    string ReportSheetName,
    string? TransactionsSheetName,
    string PeriodLabel,
    int CheckIns,
    int CheckOuts,
    int? PeakHour,
    int PeakHourCheckIns,
    double? AverageParkingMinutes,
    long GrossRevenue,
    long TotalRefunded,
    long NetRevenue,
    int TotalTransactions,
    IReadOnlyList<MonthlyPerformanceRow> MonthlyRows,
    IReadOnlyList<ReportMethodRevenueDto> ByMethod,
    IReadOnlyList<ReportTransactionTypeRevenueDto> ByTransactionType,
    IReadOnlyList<DashboardPaymentItemDto> Transactions,
    IReadOnlyList<ReportPricingPolicyDto> PricingVersions);

/// <summary>
/// Single monthly (or annual YoY) performance row uniting traffic and revenue metrics.
/// </summary>
/// <param name="Label">Row label (e.g. <c>Tháng 01</c> or <c>Năm 2026</c>).</param>
/// <param name="CheckIns">Total check-ins.</param>
/// <param name="CheckOuts">Total check-outs.</param>
/// <param name="AverageParkingMinutes">Mean stay duration in minutes, or <c>null</c>.</param>
/// <param name="TransactionCount">Completed revenue transactions count.</param>
/// <param name="GrossRevenue">Gross completed revenue in VND.</param>
/// <param name="RefundedAmount">Refunded amount in VND.</param>
/// <param name="NetRevenue">Net revenue in VND.</param>
public sealed record MonthlyPerformanceRow(
    string Label,
    int CheckIns,
    int CheckOuts,
    double? AverageParkingMinutes,
    int TransactionCount,
    long GrossRevenue,
    long RefundedAmount,
    long NetRevenue);
