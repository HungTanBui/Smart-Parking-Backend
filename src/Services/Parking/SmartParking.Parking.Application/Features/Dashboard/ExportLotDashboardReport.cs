using System.Globalization;
using System.Text;
using FluentValidation;
using MediatR;
using SmartParking.Parking.Application.Common.Constants;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.ParkingLots.Common;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Application.Features.Dashboard;

/// <summary>
/// Exports a styled multi-sheet Excel (<c>.xlsx</c>) revenue, usage, and operation report
/// for a parking lot covering <c>all</c> time, a single <c>year</c>, or a single <c>month</c>.
/// </summary>
/// <param name="LotId">Target parking lot identifier.</param>
/// <param name="Scope">Report scope: <c>all</c>, <c>year</c>, or <c>month</c>.</param>
/// <param name="Year">Calendar year (Vietnam time UTC+7), required when <paramref name="Scope"/> is <c>year</c> or <c>month</c>.</param>
/// <param name="Month">Calendar month 1–12, required when <paramref name="Scope"/> is <c>month</c>.</param>
public sealed record ExportLotDashboardReportQuery(
    Guid LotId,
    string Scope = "all",
    int? Year = null,
    int? Month = null) : IRequest<ReportExportResult>;

/// <summary>
/// Validates scope, year, and month constraints for <see cref="ExportLotDashboardReportQuery"/>.
/// </summary>
public sealed class ExportLotDashboardReportQueryValidator : AbstractValidator<ExportLotDashboardReportQuery>
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private const int MinReportYear = 2000;

    /// <summary>
    /// Initializes validation rules for <see cref="ExportLotDashboardReportQuery"/>.
    /// </summary>
    public ExportLotDashboardReportQueryValidator()
    {
        RuleFor(x => x.Scope)
            .Must(s => NormalizeScope(s) is "all" or "year" or "month")
            .WithMessage(ParkingLotMessages.DashboardExportScopeInvalid)
            .OverridePropertyName("scope");

        RuleFor(x => x)
            .Must(x =>
            {
                var scope = NormalizeScope(x.Scope);
                if (scope == "all") return true;
                var currentVnYear = (DateTime.UtcNow + VietnamOffset).Year;
                return x.Year.HasValue && x.Year.Value >= MinReportYear && x.Year.Value <= currentVnYear;
            })
            .WithMessage(ParkingLotMessages.DashboardExportYearInvalid)
            .OverridePropertyName("year");

        RuleFor(x => x)
            .Must(x =>
            {
                var scope = NormalizeScope(x.Scope);
                if (scope != "month") return true;
                if (!x.Year.HasValue || !x.Month.HasValue || x.Month.Value < 1 || x.Month.Value > 12)
                    return false;

                var vnNow = DateTime.UtcNow + VietnamOffset;
                return x.Year.Value < vnNow.Year || (x.Year.Value == vnNow.Year && x.Month.Value <= vnNow.Month);
            })
            .WithMessage(ParkingLotMessages.DashboardExportMonthInvalid)
            .OverridePropertyName("month");
    }

    /// <summary>
    /// Normalizes a raw export scope string to <c>all</c>, <c>year</c>, or <c>month</c>.
    /// </summary>
    /// <param name="scope">Raw scope query parameter.</param>
    /// <returns>Trimmed lowercase scope string.</returns>
    internal static string NormalizeScope(string? scope) =>
        string.IsNullOrWhiteSpace(scope) ? "all" : scope.Trim().ToLowerInvariant();
}

/// <summary>
/// Handles <see cref="ExportLotDashboardReportQuery"/> by aggregating slot status traffic history,
/// period-scoped Payment Service revenue reports, and active tariff into an Excel workbook.
/// </summary>
public sealed class ExportLotDashboardReportHandler : IRequestHandler<ExportLotDashboardReportQuery, ReportExportResult>
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private static readonly DateTime AllTimeMinUtc = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly string[] CanonicalMethods = ["Wallet", "PayOs", "Vnpay", "Cash"];

    private readonly IParkingLotRepository _lots;
    private readonly IParkingSlotRepository _slots;
    private readonly ILotPricingRepository _pricing;
    private readonly ILotRevenueGateway? _revenueGateway;
    private readonly IDashboardExcelExporter _exporter;

    /// <summary>
    /// Initializes a new instance of <see cref="ExportLotDashboardReportHandler"/>.
    /// </summary>
    /// <param name="lots">Parking lot repository.</param>
    /// <param name="slots">Parking slot and history repository.</param>
    /// <param name="pricing">Lot pricing policy repository.</param>
    /// <param name="exporter">Excel workbook builder.</param>
    /// <param name="revenueGateway">Optional Payment Service gRPC gateway.</param>
    public ExportLotDashboardReportHandler(
        IParkingLotRepository lots,
        IParkingSlotRepository slots,
        ILotPricingRepository pricing,
        IDashboardExcelExporter exporter,
        ILotRevenueGateway? revenueGateway = null)
    {
        _lots = lots;
        _slots = slots;
        _pricing = pricing;
        _exporter = exporter;
        _revenueGateway = revenueGateway;
    }

    /// <summary>
    /// Aggregates usage, revenue, and transactions across the requested scope and renders the Excel workbook.
    /// </summary>
    /// <param name="request">Export query specifying lot ID, scope (<c>all</c>/<c>year</c>/<c>month</c>), and optional year/month.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see cref="ReportExportResult"/> containing the file name and binary <c>.xlsx</c> content.</returns>
    public async Task<ReportExportResult> Handle(ExportLotDashboardReportQuery request, CancellationToken cancellationToken)
    {
        var lot = await _lots.GetSummaryAsync(request.LotId, cancellationToken) ?? throw ParkingLotErrors.NotFound();

        var nowUtc = DateTime.UtcNow;
        var vnToday = DateOnly.FromDateTime(nowUtc + VietnamOffset);
        var scope = ExportLotDashboardReportQueryValidator.NormalizeScope(request.Scope);

        var (fromUtc, toUtc) = ResolveUtcBounds(scope, request.Year, request.Month, vnToday);

        var revenueTask = _revenueGateway != null
            ? _revenueGateway.GetLotRevenueReportAsync(lot.Id, scope == "all" ? null : fromUtc, scope == "all" ? null : toUtc, cancellationToken)
            : Task.FromResult<LotRevenueReportDto?>(null);

        var history = await _slots.GetStatusHistoryOfLotAsync(lot.Id, fromUtc, toUtc, cancellationToken);
        var allPolicies = await _pricing.GetByLotAsync(lot.Id, cancellationToken);
        var revenueReport = await revenueTask;
        var payments = revenueReport?.Payments ?? Array.Empty<DashboardPaymentItemDto>();

        var policiesAsc = (allPolicies ?? Array.Empty<LotPricingPolicy>())
            .OrderBy(p => p.EffectiveFrom)
            .ThenBy(p => p.Version)
            .ToList();
        var currentPricing = ResolveCurrentPricing(policiesAsc, nowUtc);

        ReportPeriodSection? overview = null;
        var sections = new List<ReportPeriodSection>();

        if (scope == "all")
        {
            var years = DiscoverYearsDescending(history, payments, revenueReport?.AvailableYears, vnToday.Year);
            foreach (var y in years)
            {
                var yearHistory = history.Where(h => ToVnYear(h.ChangedAt) == y).ToList();
                var yearPayments = payments.Where(p => ToVnYear(p.PaidAtUtc) == y).OrderByDescending(p => p.PaidAtUtc).ToList();
                var (yearFromUtc, yearToUtc) = ResolveUtcBounds("year", y, null, vnToday);
                var yearPricing = ResolvePricingVersionsForPeriod(policiesAsc, yearFromUtc, yearToUtc, nowUtc);
                sections.Add(BuildYearSection(y, $"Từ 01/01/{y} đến 31/12/{y} (UTC+7)", yearHistory, yearPayments, yearPricing));
            }

            var overviewFromUtc = ToUtcStartOfVnDay(new DateOnly(years.Min(), 1, 1));
            var overviewPricing = ResolvePricingVersionsForPeriod(policiesAsc, overviewFromUtc, toUtc, nowUtc);
            overview = BuildOverviewSection(years, history, payments, sections, overviewPricing);
        }
        else if (scope == "year")
        {
            var year = request.Year!.Value;
            var yearHistory = history.Where(h => ToVnYear(h.ChangedAt) == year).ToList();
            var yearPayments = payments.Where(p => ToVnYear(p.PaidAtUtc) == year).OrderByDescending(p => p.PaidAtUtc).ToList();
            var yearPricing = ResolvePricingVersionsForPeriod(policiesAsc, fromUtc, toUtc, nowUtc);
            sections.Add(BuildYearSection(year, $"Năm {year} (01/01/{year} – 31/12/{year}, UTC+7)", yearHistory, yearPayments, yearPricing));
        }
        else
        {
            var year = request.Year!.Value;
            var month = request.Month!.Value;
            var lastDay = DateTime.DaysInMonth(year, month);
            var periodLabel = $"Tháng {month:00}/{year} (01/{month:00}/{year} – {lastDay:00}/{month:00}/{year}, UTC+7)";
            var monthPricing = ResolvePricingVersionsForPeriod(policiesAsc, fromUtc, toUtc, nowUtc);
            sections.Add(BuildMonthSection(year, month, periodLabel, history, payments.OrderByDescending(p => p.PaidAtUtc).ToList(), monthPricing));
        }

        var reportModel = new LotDashboardReportModel(
            LotId: lot.Id,
            LotName: lot.Name,
            LotStatus: lot.Status.ToString(),
            Scope: scope,
            Year: request.Year,
            Month: request.Month,
            ExportedAtUtc: nowUtc,
            RevenueAvailable: revenueReport != null,
            CurrentPricing: currentPricing,
            Overview: overview,
            Sections: sections);

        var bytes = _exporter.BuildWorkbook(reportModel);
        var fileName = BuildExportFileName(lot.Name, scope, request.Year, request.Month);
        return new ReportExportResult(fileName, bytes);
    }

    /// <summary>
    /// Resolves inclusive UTC start and exclusive UTC end bounds for the requested Vietnam-time export scope.
    /// </summary>
    /// <param name="scope">Normalized scope (<c>all</c>, <c>year</c>, or <c>month</c>).</param>
    /// <param name="year">Target calendar year.</param>
    /// <param name="month">Target calendar month (1–12).</param>
    /// <param name="vnToday">Current Vietnam calendar date.</param>
    /// <returns>Tuple of inclusive UTC start and exclusive UTC end timestamps.</returns>
    private static (DateTime FromUtc, DateTime ToUtc) ResolveUtcBounds(string scope, int? year, int? month, DateOnly vnToday)
    {
        if (scope == "year")
        {
            var y = year!.Value;
            var fromDate = new DateOnly(y, 1, 1);
            var toDate = new DateOnly(y, 12, 31);
            return (ToUtcStartOfVnDay(fromDate), ToUtcStartOfVnDay(toDate.AddDays(1)));
        }

        if (scope == "month")
        {
            var y = year!.Value;
            var m = month!.Value;
            var fromDate = new DateOnly(y, m, 1);
            var toDate = fromDate.AddMonths(1).AddDays(-1);
            return (ToUtcStartOfVnDay(fromDate), ToUtcStartOfVnDay(toDate.AddDays(1)));
        }

        return (AllTimeMinUtc, ToUtcStartOfVnDay(vnToday.AddDays(1)));
    }

    /// <summary>
    /// Converts a Vietnam calendar date into UTC midnight timestamp for that Vietnam day.
    /// </summary>
    /// <param name="vnDay">Vietnam calendar date.</param>
    /// <returns>Equivalent UTC timestamp.</returns>
    private static DateTime ToUtcStartOfVnDay(DateOnly vnDay) =>
        DateTime.SpecifyKind(vnDay.ToDateTime(TimeOnly.MinValue) - VietnamOffset, DateTimeKind.Utc);

    /// <summary>
    /// Extracts the Vietnam (UTC+7) calendar year from a UTC timestamp.
    /// </summary>
    /// <param name="utcTime">UTC timestamp.</param>
    /// <returns>Vietnam calendar year.</returns>
    private static int ToVnYear(DateTime utcTime) =>
        (DateTime.SpecifyKind(utcTime, DateTimeKind.Utc) + VietnamOffset).Year;

    /// <summary>
    /// Extracts the Vietnam (UTC+7) calendar month (1–12) from a UTC timestamp.
    /// </summary>
    /// <param name="utcTime">UTC timestamp.</param>
    /// <returns>Vietnam calendar month.</returns>
    private static int ToVnMonth(DateTime utcTime) =>
        (DateTime.SpecifyKind(utcTime, DateTimeKind.Utc) + VietnamOffset).Month;

    /// <summary>
    /// Discovers all distinct Vietnam calendar years present across slot history and payment records, ordered descending.
    /// </summary>
    /// <param name="history">Lot slot status history records.</param>
    /// <param name="payments">Completed lot payment items.</param>
    /// <param name="revenueYears">Years reported directly by Payment Service.</param>
    /// <param name="fallbackYear">Fallback year when no historical activity exists.</param>
    /// <returns>Descending list of years to generate worksheets for.</returns>
    private static IReadOnlyList<int> DiscoverYearsDescending(
        IReadOnlyList<SlotStatusHistory> history,
        IReadOnlyList<DashboardPaymentItemDto> payments,
        IReadOnlyList<int>? revenueYears,
        int fallbackYear)
    {
        var set = new HashSet<int>();
        foreach (var h in history) set.Add(ToVnYear(h.ChangedAt));
        foreach (var p in payments) set.Add(ToVnYear(p.PaidAtUtc));
        if (revenueYears != null)
        {
            foreach (var y in revenueYears) set.Add(y);
        }

        if (set.Count == 0)
        {
            set.Add(fallbackYear);
        }

        return set.OrderByDescending(y => y).ToList();
    }

    /// <summary>
    /// Builds a full 12-month <see cref="ReportPeriodSection"/> for a single calendar year.
    /// </summary>
    /// <param name="year">Target calendar year.</param>
    /// <param name="periodLabel">Display period string in Vietnamese.</param>
    /// <param name="history">Status history entries filtered to <paramref name="year"/>.</param>
    /// <param name="payments">Completed payments filtered to <paramref name="year"/>.</param>
    /// <param name="pricingVersions">Tariff versions active during <paramref name="year"/>.</param>
    /// <returns>Populated annual report section.</returns>
    private static ReportPeriodSection BuildYearSection(
        int year,
        string periodLabel,
        IReadOnlyList<SlotStatusHistory> history,
        IReadOnlyList<DashboardPaymentItemDto> payments,
        IReadOnlyList<ReportPricingPolicyDto> pricingVersions)
    {
        var traffic = ComputeTrafficMetrics(history);
        var (gross, refunded, net, byMethod, byTxType) = AggregatePayments(payments);

        var monthlyRows = Enumerable.Range(1, 12)
            .Select(m =>
            {
                var mTraffic = traffic.ByMonth.GetValueOrDefault(m);
                var mPay = payments.Where(p => ToVnMonth(p.PaidAtUtc) == m).ToList();
                var mGross = mPay.Sum(p => p.Amount);
                var mRefund = mPay.Sum(p => p.RefundedAmount);
                var mNet = Math.Max(0L, mGross - mRefund);
                double? avgMin = mTraffic.Durations.Count == 0 ? null : Math.Round(mTraffic.Durations.Average(), 1);
                return new MonthlyPerformanceRow(
                    Label: $"Tháng {m:00}",
                    CheckIns: mTraffic.CheckIns,
                    CheckOuts: mTraffic.CheckOuts,
                    AverageParkingMinutes: avgMin,
                    TransactionCount: mPay.Count,
                    GrossRevenue: mGross,
                    RefundedAmount: mRefund,
                    NetRevenue: mNet);
            })
            .ToList();

        return new ReportPeriodSection(
            Key: year.ToString(CultureInfo.InvariantCulture),
            ReportSheetName: $"Báo cáo {year}",
            TransactionsSheetName: $"Giao dịch {year}",
            PeriodLabel: periodLabel,
            CheckIns: traffic.CheckIns,
            CheckOuts: traffic.CheckOuts,
            PeakHour: traffic.PeakHour,
            PeakHourCheckIns: traffic.PeakHourCheckIns,
            AverageParkingMinutes: traffic.AverageParkingMinutes,
            GrossRevenue: gross,
            TotalRefunded: refunded,
            NetRevenue: net,
            TotalTransactions: payments.Count,
            MonthlyRows: monthlyRows,
            ByMethod: byMethod,
            ByTransactionType: byTxType,
            Transactions: payments,
            PricingVersions: pricingVersions);
    }

    /// <summary>
    /// Builds a concise single-month <see cref="ReportPeriodSection"/> without per-day or per-hour traffic tables.
    /// </summary>
    /// <param name="year">Target calendar year.</param>
    /// <param name="month">Target calendar month (1–12).</param>
    /// <param name="periodLabel">Display period string in Vietnamese.</param>
    /// <param name="history">Status history entries filtered to the month.</param>
    /// <param name="payments">Completed payments filtered to the month.</param>
    /// <param name="pricingVersions">Tariff versions active during the month.</param>
    /// <returns>Populated monthly report section.</returns>
    private static ReportPeriodSection BuildMonthSection(
        int year,
        int month,
        string periodLabel,
        IReadOnlyList<SlotStatusHistory> history,
        IReadOnlyList<DashboardPaymentItemDto> payments,
        IReadOnlyList<ReportPricingPolicyDto> pricingVersions)
    {
        var traffic = ComputeTrafficMetrics(history);
        var (gross, refunded, net, byMethod, byTxType) = AggregatePayments(payments);

        var summaryRow = new MonthlyPerformanceRow(
            Label: $"Tháng {month:00}/{year}",
            CheckIns: traffic.CheckIns,
            CheckOuts: traffic.CheckOuts,
            AverageParkingMinutes: traffic.AverageParkingMinutes,
            TransactionCount: payments.Count,
            GrossRevenue: gross,
            RefundedAmount: refunded,
            NetRevenue: net);

        return new ReportPeriodSection(
            Key: $"{month:00}-{year}",
            ReportSheetName: $"Tháng {month:00}-{year}",
            TransactionsSheetName: $"Giao dịch {month:00}-{year}",
            PeriodLabel: periodLabel,
            CheckIns: traffic.CheckIns,
            CheckOuts: traffic.CheckOuts,
            PeakHour: traffic.PeakHour,
            PeakHourCheckIns: traffic.PeakHourCheckIns,
            AverageParkingMinutes: traffic.AverageParkingMinutes,
            GrossRevenue: gross,
            TotalRefunded: refunded,
            NetRevenue: net,
            TotalTransactions: payments.Count,
            MonthlyRows: [summaryRow],
            ByMethod: byMethod,
            ByTransactionType: byTxType,
            Transactions: payments,
            PricingVersions: pricingVersions);
    }

    /// <summary>
    /// Builds the executive multi-year <c>Tổng quan</c> section summarizing year-over-year performance for <c>all</c> exports.
    /// </summary>
    /// <param name="yearsDescending">Discovered calendar years in descending order.</param>
    /// <param name="allHistory">All slot status history entries.</param>
    /// <param name="allPayments">All completed payment items.</param>
    /// <param name="yearSections">Pre-aggregated per-year report sections.</param>
    /// <param name="pricingVersions">Tariff versions active across the all-time span.</param>
    /// <returns>Overview <see cref="ReportPeriodSection"/>.</returns>
    private static ReportPeriodSection BuildOverviewSection(
        IReadOnlyList<int> yearsDescending,
        IReadOnlyList<SlotStatusHistory> allHistory,
        IReadOnlyList<DashboardPaymentItemDto> allPayments,
        IReadOnlyList<ReportPeriodSection> yearSections,
        IReadOnlyList<ReportPricingPolicyDto> pricingVersions)
    {
        var traffic = ComputeTrafficMetrics(allHistory);
        var (gross, refunded, net, byMethod, byTxType) = AggregatePayments(allPayments);

        var yoyRows = yearSections
            .Select(s => new MonthlyPerformanceRow(
                Label: $"Năm {s.Key}",
                CheckIns: s.CheckIns,
                CheckOuts: s.CheckOuts,
                AverageParkingMinutes: s.AverageParkingMinutes,
                TransactionCount: s.TotalTransactions,
                GrossRevenue: s.GrossRevenue,
                RefundedAmount: s.TotalRefunded,
                NetRevenue: s.NetRevenue))
            .ToList();

        var minYear = yearsDescending.Min();
        var maxYear = yearsDescending.Max();
        var periodLabel = minYear == maxYear
            ? $"Toàn thời gian (Năm {maxYear}, UTC+7)"
            : $"Toàn thời gian ({minYear} – {maxYear}, UTC+7)";

        return new ReportPeriodSection(
            Key: "all",
            ReportSheetName: "Tổng quan",
            TransactionsSheetName: null,
            PeriodLabel: periodLabel,
            CheckIns: traffic.CheckIns,
            CheckOuts: traffic.CheckOuts,
            PeakHour: traffic.PeakHour,
            PeakHourCheckIns: traffic.PeakHourCheckIns,
            AverageParkingMinutes: traffic.AverageParkingMinutes,
            GrossRevenue: gross,
            TotalRefunded: refunded,
            NetRevenue: net,
            TotalTransactions: allPayments.Count,
            MonthlyRows: yoyRows,
            ByMethod: byMethod,
            ByTransactionType: byTxType,
            Transactions: Array.Empty<DashboardPaymentItemDto>(),
            PricingVersions: pricingVersions);
    }

    /// <summary>
    /// Resolves the latest tariff version already effective at <paramref name="nowUtc"/>.
    /// </summary>
    /// <param name="policiesAsc">All lot policies ordered ascending by effective timestamp and version.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <returns>Mapped <see cref="ReportPricingPolicyDto"/> or <c>null</c> when the lot has no pricing policies.</returns>
    private static ReportPricingPolicyDto? ResolveCurrentPricing(IReadOnlyList<LotPricingPolicy> policiesAsc, DateTime nowUtc)
    {
        if (policiesAsc.Count == 0)
        {
            return null;
        }

        var idx = -1;
        for (var i = 0; i < policiesAsc.Count; i++)
        {
            if (policiesAsc[i].EffectiveFrom <= nowUtc)
            {
                idx = i;
            }
        }

        if (idx < 0)
        {
            idx = 0;
        }

        var current = policiesAsc[idx];
        var next = idx + 1 < policiesAsc.Count && policiesAsc[idx + 1].EffectiveFrom <= nowUtc
            ? policiesAsc[idx + 1]
            : null;
        return MapPricingPolicy(current, next?.EffectiveFrom);
    }

    /// <summary>
    /// Resolves every tariff version in effect at any point during [<paramref name="periodFromUtc"/>, <paramref name="periodToUtc"/>),
    /// ordered from oldest to newest.
    /// </summary>
    /// <param name="policiesAsc">All lot policies ordered ascending by effective timestamp and version.</param>
    /// <param name="periodFromUtc">Inclusive UTC period start.</param>
    /// <param name="periodToUtc">Exclusive UTC period end.</param>
    /// <param name="nowUtc">Current UTC timestamp so future scheduled versions are excluded.</param>
    /// <returns>Ordered list of pricing versions active during the reporting period.</returns>
    private static IReadOnlyList<ReportPricingPolicyDto> ResolvePricingVersionsForPeriod(
        IReadOnlyList<LotPricingPolicy> policiesAsc,
        DateTime periodFromUtc,
        DateTime periodToUtc,
        DateTime nowUtc)
    {
        if (policiesAsc.Count == 0)
        {
            return Array.Empty<ReportPricingPolicyDto>();
        }

        var eligible = policiesAsc
            .Where(p => p.EffectiveFrom < periodToUtc && p.EffectiveFrom <= nowUtc)
            .ToList();

        var selected = new List<LotPricingPolicy>();
        var baseline = eligible.LastOrDefault(p => p.EffectiveFrom <= periodFromUtc);
        if (baseline != null)
        {
            selected.Add(baseline);
        }

        foreach (var candidate in eligible.Where(p => p.EffectiveFrom > periodFromUtc))
        {
            if (!selected.Contains(candidate))
            {
                selected.Add(candidate);
            }
        }

        if (selected.Count == 0)
        {
            selected.Add(policiesAsc[0]);
        }

        var result = new List<ReportPricingPolicyDto>(selected.Count);
        foreach (var policy in selected)
        {
            var idx = -1;
            for (var i = 0; i < policiesAsc.Count; i++)
            {
                if (ReferenceEquals(policiesAsc[i], policy) || policiesAsc[i].Id == policy.Id)
                {
                    idx = i;
                    break;
                }
            }

            var next = idx >= 0 && idx + 1 < policiesAsc.Count && policiesAsc[idx + 1].EffectiveFrom <= nowUtc
                ? policiesAsc[idx + 1]
                : null;
            result.Add(MapPricingPolicy(policy, next?.EffectiveFrom));
        }

        return result;
    }

    /// <summary>
    /// Projects a domain <see cref="LotPricingPolicy"/> entity into a full export DTO.
    /// </summary>
    /// <param name="policy">Tariff policy version entity.</param>
    /// <param name="effectiveUntilUtc">UTC timestamp when superseded by the next active version, if any.</param>
    /// <returns>Full <see cref="ReportPricingPolicyDto"/> snapshot.</returns>
    private static ReportPricingPolicyDto MapPricingPolicy(LotPricingPolicy policy, DateTime? effectiveUntilUtc) =>
        new(
            Version: policy.Version,
            EffectiveFromUtc: policy.EffectiveFrom,
            EffectiveUntilUtc: effectiveUntilUtc,
            GraceMinutes: policy.GraceMinutes,
            RoundingMinutes: policy.RoundingMinutes,
            FirstBlockMinutes: policy.FirstBlockMinutes,
            FirstBlockPrice: policy.FirstBlockPrice,
            HourlyPrice: policy.HourlyPrice,
            ExtendedBlockMinutes: policy.ExtendedBlockMinutes,
            ExtendedBlockPrice: policy.ExtendedBlockPrice,
            OvernightFee: policy.OvernightFee,
            OvernightStart: policy.OvernightStart,
            OvernightEnd: policy.OvernightEnd,
            MonthlyFee: policy.MonthlyFee,
            PeakMultiplier: policy.PeakMultiplier,
            PeakScheduleSummary: FormatPeakSchedule(policy),
            MaxDynamicMultiplier: policy.MaxDynamicMultiplier);

    /// <summary>
    /// Formats a tariff's weekly peak schedule (or legacy two-window fallback) into concise Vietnamese text.
    /// </summary>
    /// <param name="policy">Tariff policy version.</param>
    /// <returns>Human-readable peak window description in Vietnam local time.</returns>
    private static string FormatPeakSchedule(LotPricingPolicy policy)
    {
        if (policy.PeakWindows != null)
        {
            if (policy.PeakWindows.Count == 0)
            {
                return "Không áp dụng";
            }

            return string.Join("; ", policy.PeakWindows.Select(w =>
            {
                var daysLabel = FormatIsoDays(PeakWindow.ToIsoDays(w.Days));
                var mult = w.Multiplier ?? policy.PeakMultiplier;
                return $"{w.Start:HH:mm}–{w.End:HH:mm} ({daysLabel}, ×{mult:0.##})";
            }));
        }

        var legacyWindows = new List<string>();
        if (policy.PeakStart != policy.PeakEnd)
        {
            legacyWindows.Add($"{policy.PeakStart:HH:mm}–{policy.PeakEnd:HH:mm}");
        }

        if (policy.SecondPeakStart.HasValue
            && policy.SecondPeakEnd.HasValue
            && policy.SecondPeakStart.Value != policy.SecondPeakEnd.Value)
        {
            legacyWindows.Add($"{policy.SecondPeakStart.Value:HH:mm}–{policy.SecondPeakEnd.Value:HH:mm}");
        }

        if (legacyWindows.Count == 0)
        {
            return "Không áp dụng";
        }

        var legacyDays = policy.PeakWeekdaysOnly ? "Thứ 2 – Thứ 6" : "Cả tuần";
        return $"{string.Join(", ", legacyWindows)} ({legacyDays}, ×{policy.PeakMultiplier:0.##})";
    }

    /// <summary>
    /// Converts sorted ISO day numbers (1 = Monday … 7 = Sunday) into concise Vietnamese labels.
    /// </summary>
    /// <param name="isoDays">Sorted ISO day numbers.</param>
    /// <returns>Vietnamese day-of-week summary.</returns>
    private static string FormatIsoDays(IReadOnlyList<int> isoDays)
    {
        if (isoDays.Count == 0) return "Không";
        if (isoDays.Count == 7) return "Cả tuần";
        if (isoDays.SequenceEqual([1, 2, 3, 4, 5])) return "Thứ 2 – Thứ 6";
        if (isoDays.SequenceEqual([6, 7])) return "Cuối tuần (T7 – CN)";

        string[] names = ["", "T2", "T3", "T4", "T5", "T6", "T7", "CN"];
        return string.Join(", ", isoDays.Where(d => d is >= 1 and <= 7).Select(d => names[d]));
    }

    /// <summary>
    /// Normalizes a payment record directly into canonical business transaction categories
    /// (<c>SessionFee</c>, <c>BookingDeposit</c>, <c>MonthlySubscription</c>, or <c>Other</c>).
    /// </summary>
    /// <param name="paymentType">Raw payment type enum name from Payment Service.</param>
    /// <param name="transactionType">Legacy or granular transaction sub-type label.</param>
    /// <returns>Canonical category code aligned with actual <c>PaymentType</c> values.</returns>
    public static string NormalizeReportTransactionType(string? paymentType, string? transactionType)
    {
        var pt = paymentType?.Trim();
        var tx = transactionType?.Trim();

        if (string.Equals(pt, "MonthlySubscription", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tx, "MonthlySubscription", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tx, "MonthlyRenewal", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tx, "MonthlyBooking", StringComparison.OrdinalIgnoreCase))
        {
            return "MonthlySubscription";
        }

        if (string.Equals(pt, "BookingDeposit", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tx, "BookingDeposit", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tx, "HourlyBooking", StringComparison.OrdinalIgnoreCase))
        {
            return "BookingDeposit";
        }

        if (string.Equals(pt, "SessionFee", StringComparison.OrdinalIgnoreCase)
            || string.Equals(pt, "DebtSettlement", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tx, "SessionFee", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tx, "HourlySession", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tx, "ManualHourly", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tx, "OvernightSession", StringComparison.OrdinalIgnoreCase)
            || string.Equals(tx, "DebtSettlement", StringComparison.OrdinalIgnoreCase))
        {
            return "SessionFee";
        }

        return "Other";
    }

    /// <summary>
    /// Aggregates gross/refunded/net revenue totals and method/transaction-type breakdowns over a set of payments.
    /// </summary>
    /// <param name="payments">Completed payment records in scope.</param>
    /// <returns>Aggregated totals and breakdowns.</returns>
    private static (
        long Gross,
        long Refunded,
        long Net,
        IReadOnlyList<ReportMethodRevenueDto> ByMethod,
        IReadOnlyList<ReportTransactionTypeRevenueDto> ByTransactionType)
        AggregatePayments(IReadOnlyList<DashboardPaymentItemDto> payments)
    {
        long gross = 0;
        long refunded = 0;
        long net = 0;

        var methodStats = new Dictionary<string, (long Gross, long Refunded, long Net, int Count)>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in CanonicalMethods)
        {
            methodStats[m] = (0L, 0L, 0L, 0);
        }

        var txStats = new Dictionary<string, (long Gross, long Refunded, long Net, int Count)>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in payments)
        {
            var pNet = Math.Max(0L, p.Amount - p.RefundedAmount);
            gross += p.Amount;
            refunded += p.RefundedAmount;
            net += pNet;

            var mKey = string.IsNullOrWhiteSpace(p.PaymentMethod) ? "Other" : p.PaymentMethod;
            var mCur = methodStats.GetValueOrDefault(mKey);
            methodStats[mKey] = (mCur.Gross + p.Amount, mCur.Refunded + p.RefundedAmount, mCur.Net + pNet, mCur.Count + 1);

            var tKey = NormalizeReportTransactionType(p.PaymentType, p.TransactionType);
            var tCur = txStats.GetValueOrDefault(tKey);
            txStats[tKey] = (tCur.Gross + p.Amount, tCur.Refunded + p.RefundedAmount, tCur.Net + pNet, tCur.Count + 1);
        }

        var byMethod = CanonicalMethods
            .Select(m => new ReportMethodRevenueDto(m, methodStats[m].Gross, methodStats[m].Refunded, methodStats[m].Net, methodStats[m].Count))
            .Concat(methodStats
                .Where(kv => !CanonicalMethods.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) && kv.Value.Count > 0)
                .Select(kv => new ReportMethodRevenueDto(kv.Key, kv.Value.Gross, kv.Value.Refunded, kv.Value.Net, kv.Value.Count)))
            .ToList();

        var byTxType = txStats
            .Select(kv => new ReportTransactionTypeRevenueDto(kv.Key, kv.Value.Gross, kv.Value.Refunded, kv.Value.Net, kv.Value.Count))
            .OrderByDescending(x => x.NetAmount)
            .ThenByDescending(x => x.Count)
            .ToList();

        return (gross, refunded, net, byMethod, byTxType);
    }

    private sealed record TrafficSummary(
        int CheckIns,
        int CheckOuts,
        int? PeakHour,
        int PeakHourCheckIns,
        double? AverageParkingMinutes,
        Dictionary<int, (int CheckIns, int CheckOuts, List<double> Durations)> ByMonth);

    /// <summary>
    /// Computes high-level check-in/out totals, peak hour, average stay duration, and monthly rollups from slot status history.
    /// </summary>
    /// <param name="history">Ordered slot status transitions in scope.</param>
    /// <returns>Aggregated <see cref="TrafficSummary"/>.</returns>
    private static TrafficSummary ComputeTrafficMetrics(IReadOnlyList<SlotStatusHistory> history)
    {
        var hourlyIn = new int[24];
        var lastCheckIn = new Dictionary<Guid, DateTime>();
        var durations = new List<double>();
        var byMonth = new Dictionary<int, (int CheckIns, int CheckOuts, List<double> Durations)>();

        for (var m = 1; m <= 12; m++)
        {
            byMonth[m] = (0, 0, new List<double>());
        }

        var checkOuts = 0;

        foreach (var change in history.OrderBy(h => h.ChangedAt).ThenBy(h => h.Id))
        {
            var local = DateTime.SpecifyKind(change.ChangedAt, DateTimeKind.Utc) + VietnamOffset;
            var bucket = byMonth[local.Month];

            if (change.NewStatus == SlotStatus.Occupied && change.OldStatus != SlotStatus.Occupied)
            {
                hourlyIn[local.Hour]++;
                byMonth[local.Month] = (bucket.CheckIns + 1, bucket.CheckOuts, bucket.Durations);
                lastCheckIn[change.SlotId] = change.ChangedAt;
            }
            else if (change.OldStatus == SlotStatus.Occupied && change.NewStatus != SlotStatus.Occupied)
            {
                checkOuts++;
                byMonth[local.Month] = (bucket.CheckIns, bucket.CheckOuts + 1, bucket.Durations);
                if (lastCheckIn.Remove(change.SlotId, out var startedAt))
                {
                    var mins = (change.ChangedAt - startedAt).TotalMinutes;
                    if (mins >= 0)
                    {
                        durations.Add(mins);
                        bucket.Durations.Add(mins);
                    }
                }
            }
        }

        var checkIns = hourlyIn.Sum();
        var peakCount = hourlyIn.Max();
        int? peakHour = peakCount > 0 ? Array.IndexOf(hourlyIn, peakCount) : null;
        double? avgMinutes = durations.Count == 0 ? null : Math.Round(durations.Average(), 1);

        return new TrafficSummary(checkIns, checkOuts, peakHour, peakCount, avgMinutes, byMonth);
    }

    /// <summary>
    /// Builds a sanitized ASCII download file name for the exported Excel workbook.
    /// </summary>
    /// <param name="lotName">Parking lot display name.</param>
    /// <param name="scope">Normalized report scope.</param>
    /// <param name="year">Optional year.</param>
    /// <param name="month">Optional month.</param>
    /// <returns>File name ending in <c>.xlsx</c>.</returns>
    internal static string BuildExportFileName(string lotName, string scope, int? year, int? month)
    {
        var slug = NormalizeSlug(lotName);
        return scope switch
        {
            "year" => $"bao-cao-{slug}-{year}.xlsx",
            "month" => $"bao-cao-{slug}-{year}-{month:00}.xlsx",
            _ => $"bao-cao-{slug}-toan-thoi-gian.xlsx"
        };
    }

    /// <summary>
    /// Normalizes a Vietnamese string into an ASCII lowercase hyphenated slug.
    /// </summary>
    /// <param name="raw">Raw lot name string.</param>
    /// <returns>Sanitized slug string.</returns>
    private static string NormalizeSlug(string raw)
    {
        var decomposed = (raw ?? string.Empty).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasDash = false;

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;

            var mapped = ch switch
            {
                'đ' => 'd',
                'Đ' => 'd',
                _ => char.ToLowerInvariant(ch)
            };

            if ((mapped >= 'a' && mapped <= 'z') || (mapped >= '0' && mapped <= '9'))
            {
                sb.Append(mapped);
                lastWasDash = false;
            }
            else if (!lastWasDash && sb.Length > 0)
            {
                sb.Append('-');
                lastWasDash = true;
            }
        }

        var result = sb.ToString().Trim('-');
        return string.IsNullOrEmpty(result) ? "bai-do" : result;
    }
}
