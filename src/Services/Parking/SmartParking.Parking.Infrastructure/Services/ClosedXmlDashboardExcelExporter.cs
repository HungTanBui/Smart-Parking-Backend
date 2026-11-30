using System.Text.RegularExpressions;
using ClosedXML.Excel;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Dashboard;
using SmartParking.Parking.Application.Interfaces;

namespace SmartParking.Parking.Infrastructure.Services;

/// <summary>
/// Builds formatted multi-sheet Excel (<c>.xlsx</c>) Lot Revenue, Usage &amp; Operation reports via ClosedXML.
/// </summary>
public sealed class ClosedXmlDashboardExcelExporter : IDashboardExcelExporter
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private static readonly Regex VietnamesePlateRegex = new(
        @"\b\d{2}(?:[A-Z]{1,2}-|-[A-Z]{1,2}\d\s)(?:\d{3}\.\d{2}|\d{4,5})\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly XLColor NavyHeader = XLColor.FromHtml("#0F3D5E");
    private static readonly XLColor TableHeaderBg = XLColor.FromHtml("#1D5B88");
    private static readonly XLColor SectionHeaderBg = XLColor.FromHtml("#E2EEF8");
    private static readonly XLColor MetaBg = XLColor.FromHtml("#F1F5F9");
    private static readonly XLColor ZebraBg = XLColor.FromHtml("#F8FAFC");
    private static readonly XLColor TotalRowBg = XLColor.FromHtml("#E6F4EA");
    private static readonly XLColor TotalTextColor = XLColor.FromHtml("#0F5132");
    private static readonly XLColor RefundRowBg = XLColor.FromHtml("#FFF7ED");
    private static readonly XLColor RefundTextColor = XLColor.FromHtml("#B45309");
    private static readonly XLColor BorderColor = XLColor.FromHtml("#CBD5E1");
    private static readonly XLColor MutedText = XLColor.FromHtml("#475569");

    private const string CurrencyFormat = "#,##0 \"₫\"";
    private const string IntegerFormat = "#,##0";
    private const string PercentFormat = "0.0%";
    private const string DecimalFormat = "0.0";

    /// <inheritdoc/>
    public byte[] BuildWorkbook(LotDashboardReportModel report)
    {
        using var workbook = new XLWorkbook();
        workbook.Style.Font.FontName = "Calibri";
        workbook.Style.Font.FontSize = 11;

        if (report.Overview != null)
        {
            BuildReportSheet(workbook, report, report.Overview, isOverview: true);
        }

        foreach (var section in report.Sections)
        {
            BuildReportSheet(workbook, report, section, isOverview: false);

            if (!string.IsNullOrWhiteSpace(section.TransactionsSheetName))
            {
                BuildTransactionsSheet(workbook, report, section);
            }
        }

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Renders an executive summary worksheet (<c>Tổng quan</c>, <c>Báo cáo YYYY</c>, or <c>Tháng MM-YYYY</c>).
    /// </summary>
    /// <param name="workbook">Target ClosedXML workbook.</param>
    /// <param name="report">Full report model.</param>
    /// <param name="section">Section metrics to render.</param>
    /// <param name="isOverview">Whether this worksheet is the multi-year executive overview.</param>
    private static void BuildReportSheet(
        XLWorkbook workbook,
        LotDashboardReportModel report,
        ReportPeriodSection section,
        bool isOverview)
    {
        var ws = workbook.Worksheets.Add(SanitizeSheetName(section.ReportSheetName));
        ws.ShowGridLines = true;

        var exportedVn = FormatVnDateTime(report.ExportedAtUtc);
        var tariffLabel = section.PricingVersions.Count switch
        {
            > 1 => $"v{section.PricingVersions[0].Version} → v{section.PricingVersions[^1].Version} ({section.PricingVersions.Count} phiên bản)",
            1 => $"v{section.PricingVersions[0].Version} (từ {FormatVnDateTime(section.PricingVersions[0].EffectiveFromUtc)})",
            _ => report.CurrentPricing != null
                ? $"v{report.CurrentPricing.Version} (từ {FormatVnDateTime(report.CurrentPricing.EffectiveFromUtc)})"
                : "Chưa thiết lập"
        };

        // Row 1: Title banner
        ws.Range("A1:I1").Merge();
        var titleCell = ws.Cell("A1");
        titleCell.Value = isOverview
            ? $"SPACEIN — TỔNG QUAN BÁO CÁO BÃI XE: {report.LotName.ToUpperInvariant()}"
            : $"SPACEIN — BÁO CÁO DOANH THU, LƯU LƯỢNG & VẬN HÀNH: {report.LotName.ToUpperInvariant()}";
        ApplyBannerStyle(ws.Range("A1:I1"), 14, 30);

        // Rows 2-3: Metadata bar
        ws.Range("A2:I2").Style.Fill.BackgroundColor = MetaBg;
        ws.Range("A3:I3").Style.Fill.BackgroundColor = MetaBg;
        ws.Cell("A2").Value = "Kỳ báo cáo:";
        ws.Cell("A2").Style.Font.Bold = true;
        ws.Range("B2:E2").Merge().Value = section.PeriodLabel;
        ws.Cell("F2").Value = "Xuất lúc (VN):";
        ws.Cell("F2").Style.Font.Bold = true;
        ws.Range("G2:I2").Merge().Value = exportedVn;

        ws.Cell("A3").Value = "Trạng thái bãi:";
        ws.Cell("A3").Style.Font.Bold = true;
        ws.Range("B3:E3").Merge().Value = LotStatusLabel(report.LotStatus);
        ws.Cell("F3").Value = "Bảng giá áp dụng:";
        ws.Cell("F3").Style.Font.Bold = true;
        ws.Range("G3:I3").Merge().Value = tariffLabel;

        var metaRange = ws.Range("A2:I3");
        metaRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        metaRange.Style.Border.OutsideBorderColor = BorderColor;
        metaRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Row(2).Height = 20;
        ws.Row(3).Height = 20;

        var row = 5;

        // Section 1: Executive KPI Summary (Revenue left A-D, Usage right F-I)
        row = WriteSectionHeader(ws, row, 9, "1. TỔNG HỢP CHỈ SỐ ĐIỀU HÀNH (KPI)");

        WriteSubTableHeader(ws.Range(row, 1, row, 4), ["Chỉ tiêu doanh thu", "", "Giá trị", "Ghi chú"]);
        ws.Range(row, 1, row, 2).Merge();
        WriteSubTableHeader(ws.Range(row, 6, row, 9), ["Chỉ tiêu lưu lượng & vận hành", "", "Giá trị", "Ghi chú"]);
        ws.Range(row, 6, row, 7).Merge();
        ws.Row(row).Height = 22;
        row++;

        var avgTicket = section.TotalTransactions > 0
            ? Math.Round((double)section.NetRevenue / section.TotalTransactions, 0, MidpointRounding.AwayFromZero)
            : 0d;

        var revKpis = new (string Label, object Value, string Format, string Note)[]
        {
            ("Doanh thu gộp", section.GrossRevenue, CurrencyFormat, report.RevenueAvailable ? "Tổng thu trước hoàn tiền" : "Chưa kết nối Payment"),
            ("Tổng hoàn tiền", section.TotalRefunded, CurrencyFormat, "Ví SPACEIN & hoàn tiền mặt"),
            ("Doanh thu thuần", section.NetRevenue, CurrencyFormat, "Doanh thu thực nhận"),
            ("Tổng số giao dịch", section.TotalTransactions, IntegerFormat, "Giao dịch hoàn tất"),
            ("Doanh thu TB / giao dịch", avgTicket, CurrencyFormat, "Doanh thu thuần / giao dịch")
        };

        var usageKpis = new (string Label, object Value, string Format, string Note)[]
        {
            ("Tổng lượt xe vào", section.CheckIns, IntegerFormat, "Theo lịch sử trạng thái ô"),
            ("Tổng lượt xe ra", section.CheckOuts, IntegerFormat, "Theo lịch sử trạng thái ô"),
            ("Giờ cao điểm", FormatPeakHour(section.PeakHour), "@", section.PeakHour.HasValue ? $"{section.PeakHourCheckIns:#,##0} lượt vào" : "Chưa có dữ liệu"),
            ("Thời gian đỗ trung bình", section.AverageParkingMinutes.HasValue ? FormatMinutes(section.AverageParkingMinutes.Value) : "–", "@", section.AverageParkingMinutes.HasValue ? $"{section.AverageParkingMinutes.Value:0.0} phút/lượt" : "Chưa đủ dữ liệu")
        };

        var kpiRows = Math.Max(revKpis.Length, usageKpis.Length);
        var kpiStart = row;
        for (var i = 0; i < kpiRows; i++)
        {
            var r = kpiStart + i;
            var bg = i % 2 == 1 ? ZebraBg : XLColor.White;

            if (i < revKpis.Length)
            {
                // Left Revenue KPI
                ws.Range(r, 1, r, 2).Merge().Value = revKpis[i].Label;
                ws.Cell(r, 1).Style.Font.Bold = true;
                var valLeft = ws.Cell(r, 3);
                SetCellValue(valLeft, revKpis[i].Value);
                valLeft.Style.NumberFormat.Format = revKpis[i].Format;
                valLeft.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                valLeft.Style.Font.Bold = i == 2;
                ws.Cell(r, 4).Value = revKpis[i].Note;
                ws.Cell(r, 4).Style.Font.FontColor = MutedText;
                StyleRangeRow(ws.Range(r, 1, r, 4), bg);
            }

            if (i < usageKpis.Length)
            {
                // Right Usage KPI
                ws.Range(r, 6, r, 7).Merge().Value = usageKpis[i].Label;
                ws.Cell(r, 6).Style.Font.Bold = true;
                var valRight = ws.Cell(r, 8);
                SetCellValue(valRight, usageKpis[i].Value);
                valRight.Style.NumberFormat.Format = usageKpis[i].Format;
                valRight.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                valRight.Style.Font.Bold = i is 0 or 1;
                ws.Cell(r, 9).Value = usageKpis[i].Note;
                ws.Cell(r, 9).Style.Font.FontColor = MutedText;
                StyleRangeRow(ws.Range(r, 6, r, 9), bg);
            }

            ws.Row(r).Height = 20;
        }

        row = kpiStart + kpiRows + 1;

        // Section 2: Monthly / YoY / Month summary performance table (EXCLUDES per-day & per-hour traffic)
        var periodSectionTitle = isOverview
            ? "2. SO SÁNH HIỆU QUẢ THEO NĂM"
            : section.MonthlyRows.Count > 1
                ? "2. HIỆU QUẢ HOẠT ĐỘNG THEO THÁNG"
                : "2. TÓM TẮT HIỆU QUẢ KỲ BÁO CÁO THÁNG";
        row = WriteSectionHeader(ws, row, 9, periodSectionTitle);

        WriteTableHeaderRow(ws, row,
        [
            isOverview ? "Năm" : (section.MonthlyRows.Count > 1 ? "Tháng" : "Kỳ thống kê"),
            "Lượt vào",
            "Lượt ra",
            "Đỗ TB (phút)",
            "Số GD",
            "Doanh thu gộp (VND)",
            "Hoàn tiền (VND)",
            "Doanh thu thuần (VND)",
            "Tỷ trọng thuần"
        ]);
        row++;

        var perfStart = row;
        var perfEnd = perfStart + section.MonthlyRows.Count - 1;
        var perfTotalRow = perfEnd + 1;

        for (var i = 0; i < section.MonthlyRows.Count; i++)
        {
            var m = section.MonthlyRows[i];
            var r = perfStart + i;
            var bg = i % 2 == 1 ? ZebraBg : XLColor.White;

            ws.Cell(r, 1).Value = m.Label;
            ws.Cell(r, 1).Style.Font.Bold = true;
            SetIntCell(ws.Cell(r, 2), m.CheckIns);
            SetIntCell(ws.Cell(r, 3), m.CheckOuts);
            if (m.AverageParkingMinutes.HasValue)
            {
                ws.Cell(r, 4).Value = m.AverageParkingMinutes.Value;
                ws.Cell(r, 4).Style.NumberFormat.Format = DecimalFormat;
                ws.Cell(r, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            }
            else
            {
                ws.Cell(r, 4).Value = "–";
                ws.Cell(r, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }
            SetIntCell(ws.Cell(r, 5), m.TransactionCount);
            SetCurrencyCell(ws.Cell(r, 6), m.GrossRevenue);
            SetCurrencyCell(ws.Cell(r, 7), m.RefundedAmount);
            if (m.RefundedAmount > 0)
            {
                ws.Cell(r, 7).Style.Font.FontColor = RefundTextColor;
                ws.Cell(r, 7).Style.Font.Bold = true;
            }
            SetCurrencyCell(ws.Cell(r, 8), m.NetRevenue);
            ws.Cell(r, 9).FormulaA1 = $"=IF(H${perfTotalRow}=0,0,H{r}/H${perfTotalRow})";
            ws.Cell(r, 9).Style.NumberFormat.Format = PercentFormat;
            ws.Cell(r, 9).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            StyleRangeRow(ws.Range(r, 1, r, 9), bg);
            ws.Row(r).Height = 20;
        }

        // Tổng cộng row using native =SUM(...) formulas
        ws.Cell(perfTotalRow, 1).Value = "Tổng cộng";
        ws.Cell(perfTotalRow, 2).FormulaA1 = $"=SUM(B{perfStart}:B{perfEnd})";
        ws.Cell(perfTotalRow, 2).Style.NumberFormat.Format = IntegerFormat;
        ws.Cell(perfTotalRow, 3).FormulaA1 = $"=SUM(C{perfStart}:C{perfEnd})";
        ws.Cell(perfTotalRow, 3).Style.NumberFormat.Format = IntegerFormat;
        ws.Cell(perfTotalRow, 4).Value = section.AverageParkingMinutes.HasValue ? section.AverageParkingMinutes.Value : "–";
        if (section.AverageParkingMinutes.HasValue)
        {
            ws.Cell(perfTotalRow, 4).Style.NumberFormat.Format = DecimalFormat;
            ws.Cell(perfTotalRow, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        }
        else
        {
            ws.Cell(perfTotalRow, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        }
        ws.Cell(perfTotalRow, 5).FormulaA1 = $"=SUM(E{perfStart}:E{perfEnd})";
        ws.Cell(perfTotalRow, 5).Style.NumberFormat.Format = IntegerFormat;
        ws.Cell(perfTotalRow, 6).FormulaA1 = $"=SUM(F{perfStart}:F{perfEnd})";
        ws.Cell(perfTotalRow, 6).Style.NumberFormat.Format = CurrencyFormat;
        ws.Cell(perfTotalRow, 7).FormulaA1 = $"=SUM(G{perfStart}:G{perfEnd})";
        ws.Cell(perfTotalRow, 7).Style.NumberFormat.Format = CurrencyFormat;
        ws.Cell(perfTotalRow, 8).FormulaA1 = $"=SUM(H{perfStart}:H{perfEnd})";
        ws.Cell(perfTotalRow, 8).Style.NumberFormat.Format = CurrencyFormat;
        ws.Cell(perfTotalRow, 9).FormulaA1 = $"=IF(H{perfTotalRow}=0,0,1)";
        ws.Cell(perfTotalRow, 9).Style.NumberFormat.Format = PercentFormat;
        StyleTotalRow(ws.Range(perfTotalRow, 1, perfTotalRow, 9));
        ws.Row(perfTotalRow).Height = 22;

        row = perfTotalRow + 2;

        // Section 3: Revenue by Payment Method
        row = WriteSectionHeader(ws, row, 6, "3. CƠ CẤU DOANH THU THEO PHƯƠNG THỨC THANH TOÁN");
        WriteTableHeaderRow(ws, row,
        [
            "Phương thức thanh toán",
            "Số GD",
            "Doanh thu gộp (VND)",
            "Hoàn tiền (VND)",
            "Doanh thu thuần (VND)",
            "Tỷ trọng thuần"
        ]);
        row++;

        var methodRows = section.ByMethod.Count > 0
            ? section.ByMethod
            : [new ReportMethodRevenueDto("Chưa có dữ liệu", 0, 0, 0, 0)];
        var mStart = row;
        var mEnd = mStart + methodRows.Count - 1;
        var mTotal = mEnd + 1;

        for (var i = 0; i < methodRows.Count; i++)
        {
            var m = methodRows[i];
            var r = mStart + i;
            var bg = i % 2 == 1 ? ZebraBg : XLColor.White;

            ws.Cell(r, 1).Value = PaymentMethodLabel(m.Method);
            ws.Cell(r, 1).Style.Font.Bold = true;
            SetIntCell(ws.Cell(r, 2), m.Count);
            SetCurrencyCell(ws.Cell(r, 3), m.GrossAmount);
            SetCurrencyCell(ws.Cell(r, 4), m.RefundedAmount);
            if (m.RefundedAmount > 0) ws.Cell(r, 4).Style.Font.FontColor = RefundTextColor;
            SetCurrencyCell(ws.Cell(r, 5), m.NetAmount);
            ws.Cell(r, 6).FormulaA1 = $"=IF(E${mTotal}=0,0,E{r}/E${mTotal})";
            ws.Cell(r, 6).Style.NumberFormat.Format = PercentFormat;
            ws.Cell(r, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

            StyleRangeRow(ws.Range(r, 1, r, 6), bg);
            ws.Row(r).Height = 20;
        }

        WriteBreakdownTotalRow(ws, mTotal, mStart, mEnd);
        row = mTotal + 2;

        // Section 4: Revenue by Transaction Type
        row = WriteSectionHeader(ws, row, 6, "4. CƠ CẤU DOANH THU THEO LOẠI GIAO DỊCH");
        WriteTableHeaderRow(ws, row,
        [
            "Loại giao dịch",
            "Số GD",
            "Doanh thu gộp (VND)",
            "Hoàn tiền (VND)",
            "Doanh thu thuần (VND)",
            "Tỷ trọng thuần"
        ]);
        row++;

        if (section.ByTransactionType.Count == 0)
        {
            ws.Range(row, 1, row, 6).Merge().Value = "Không phát sinh giao dịch doanh thu trong kỳ báo cáo.";
            ws.Cell(row, 1).Style.Font.FontColor = MutedText;
            ws.Cell(row, 1).Style.Font.Italic = true;
            ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            StyleRangeRow(ws.Range(row, 1, row, 6), ZebraBg);
            ws.Row(row).Height = 22;
            row += 2;
        }
        else
        {
            var tStart = row;
            var tEnd = tStart + section.ByTransactionType.Count - 1;
            var tTotal = tEnd + 1;

            for (var i = 0; i < section.ByTransactionType.Count; i++)
            {
                var t = section.ByTransactionType[i];
                var r = tStart + i;
                var bg = i % 2 == 1 ? ZebraBg : XLColor.White;

                ws.Cell(r, 1).Value = TransactionTypeLabel(t.TransactionType, null);
                ws.Cell(r, 1).Style.Font.Bold = true;
                SetIntCell(ws.Cell(r, 2), t.Count);
                SetCurrencyCell(ws.Cell(r, 3), t.GrossAmount);
                SetCurrencyCell(ws.Cell(r, 4), t.RefundedAmount);
                if (t.RefundedAmount > 0) ws.Cell(r, 4).Style.Font.FontColor = RefundTextColor;
                SetCurrencyCell(ws.Cell(r, 5), t.NetAmount);
                ws.Cell(r, 6).FormulaA1 = $"=IF(E${tTotal}=0,0,E{r}/E${tTotal})";
                ws.Cell(r, 6).Style.NumberFormat.Format = PercentFormat;
                ws.Cell(r, 6).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;

                StyleRangeRow(ws.Range(r, 1, r, 6), bg);
                ws.Row(r).Height = 20;
            }

            WriteBreakdownTotalRow(ws, tTotal, tStart, tEnd);
            row = tTotal + 2;
        }

        // Section 5: Complete Tariff Table(s) Active During Exported Period
        var pricingTitle = section.PricingVersions.Count > 1
            ? $"5. BẢNG GIÁ ÁP DỤNG TRONG KỲ ({section.PricingVersions.Count} phiên bản)"
            : "5. BẢNG GIÁ ÁP DỤNG TRONG KỲ";
        row = WriteSectionHeader(ws, row, 6, pricingTitle);
        if (section.PricingVersions.Count == 0)
        {
            ws.Range(row, 1, row, 6).Merge().Value = "Bãi chưa thiết lập bảng giá áp dụng.";
            ws.Cell(row, 1).Style.Font.FontColor = MutedText;
            ws.Cell(row, 1).Style.Font.Italic = true;
            ws.Cell(row, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            StyleRangeRow(ws.Range(row, 1, row, 6), ZebraBg);
            ws.Row(row).Height = 22;
        }
        else
        {
            for (var vIdx = 0; vIdx < section.PricingVersions.Count; vIdx++)
            {
                if (vIdx > 0)
                {
                    row++;
                }

                row = WritePricingVersionTable(ws, row, section.PricingVersions[vIdx]);
            }
        }

        ConfigurePrintAndWidths(ws, 9, [28, 16, 16, 16, 16, 22, 18, 22, 18]);
    }

    /// <summary>
    /// Renders a dedicated transaction ledger worksheet (<c>Giao dịch ...</c>) with 11 columns,
    /// refund row highlighting, frozen headers, and native <c>=SUM</c> formulas.
    /// </summary>
    /// <param name="workbook">Target ClosedXML workbook.</param>
    /// <param name="report">Full report model.</param>
    /// <param name="section">Section whose transactions are exported.</param>
    private static void BuildTransactionsSheet(
        XLWorkbook workbook,
        LotDashboardReportModel report,
        ReportPeriodSection section)
    {
        var sheetName = SanitizeSheetName(section.TransactionsSheetName!);
        var ws = workbook.Worksheets.Add(sheetName);
        ws.ShowGridLines = true;

        ws.Range("A1:K1").Merge().Value = $"SPACEIN — CHI TIẾT GIAO DỊCH: {report.LotName.ToUpperInvariant()} ({section.PeriodLabel})";
        ApplyBannerStyle(ws.Range("A1:K1"), 13, 28);

        ws.Range("A2:K2").Merge().Value =
            $"Tổng số giao dịch: {section.TotalTransactions:#,##0} | Doanh thu gộp: {section.GrossRevenue:#,##0} ₫ | Hoàn tiền: {section.TotalRefunded:#,##0} ₫ | Doanh thu thuần: {section.NetRevenue:#,##0} ₫ (Giờ VN UTC+7)";
        ws.Range("A2:K2").Style.Fill.BackgroundColor = MetaBg;
        ws.Range("A2:K2").Style.Font.Bold = true;
        ws.Range("A2:K2").Style.Font.FontColor = MutedText;
        ws.Range("A2:K2").Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Row(2).Height = 20;

        const int headerRow = 4;
        WriteTableHeaderRow(ws, headerRow,
        [
            "STT",
            "Mã giao dịch",
            "Thời gian (VN)",
            "Biển số",
            "Loại xe",
            "Loại giao dịch",
            "Phương thức",
            "Doanh thu gộp (VND)",
            "Hoàn tiền (VND)",
            "Doanh thu thuần (VND)",
            "Ghi chú"
        ]);
        ws.Row(headerRow).Height = 24;
        ws.SheetView.FreezeRows(headerRow);

        var ordered = section.Transactions.OrderByDescending(p => p.PaidAtUtc).ToList();
        if (ordered.Count == 0)
        {
            const int emptyRow = headerRow + 1;
            ws.Range(emptyRow, 1, emptyRow, 11).Merge().Value = "Không có giao dịch hoàn tất nào trong kỳ báo cáo.";
            ws.Cell(emptyRow, 1).Style.Font.Italic = true;
            ws.Cell(emptyRow, 1).Style.Font.FontColor = MutedText;
            ws.Cell(emptyRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            StyleRangeRow(ws.Range(emptyRow, 1, emptyRow, 11), ZebraBg);
            ws.Row(emptyRow).Height = 24;
        }
        else
        {
            var dataStart = headerRow + 1;
            for (var i = 0; i < ordered.Count; i++)
            {
                var p = ordered[i];
                var r = dataStart + i;
                var hasRefund = p.RefundedAmount > 0;
                var bg = hasRefund ? RefundRowBg : (i % 2 == 1 ? ZebraBg : XLColor.White);

                var vnTime = (DateTime.SpecifyKind(p.PaidAtUtc, DateTimeKind.Utc) + VietnamOffset)
                    .ToString("dd/MM/yyyy HH:mm");
                var plate = ResolvePlate(p);
                var vehicleKind = VehicleTypeLabel(p.VehicleType);
                var txLabel = TransactionTypeLabel(p.TransactionType, p.PaymentType);
                var methodLabel = PaymentMethodLabel(p.PaymentMethod);

                ws.Cell(r, 1).Value = i + 1;
                ws.Cell(r, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                ws.Cell(r, 2).Value = p.TransactionReference;
                ws.Cell(r, 2).Style.Font.Bold = true;
                ws.Cell(r, 3).Value = vnTime;
                ws.Cell(r, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                ws.Cell(r, 4).Value = plate;
                ws.Cell(r, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                ws.Cell(r, 5).Value = string.IsNullOrWhiteSpace(vehicleKind) ? "–" : vehicleKind;
                ws.Cell(r, 6).Value = txLabel;
                ws.Cell(r, 7).Value = methodLabel;
                ws.Cell(r, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                SetCurrencyCell(ws.Cell(r, 8), p.Amount);
                SetCurrencyCell(ws.Cell(r, 9), p.RefundedAmount);
                if (hasRefund)
                {
                    ws.Cell(r, 9).Style.Font.FontColor = RefundTextColor;
                    ws.Cell(r, 9).Style.Font.Bold = true;
                }

                ws.Cell(r, 10).FormulaA1 = $"=MAX(0,H{r}-I{r})";
                ws.Cell(r, 10).Style.NumberFormat.Format = CurrencyFormat;
                ws.Cell(r, 10).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                ws.Cell(r, 10).Style.Font.Bold = true;

                ws.Cell(r, 11).Value = p.OrderInfo ?? string.Empty;

                StyleRangeRow(ws.Range(r, 1, r, 11), bg);
                ws.Row(r).Height = 20;
            }

            var dataEnd = dataStart + ordered.Count - 1;
            var totalRow = dataEnd + 1;

            ws.Range(totalRow, 1, totalRow, 7).Merge().Value = $"Tổng cộng ({ordered.Count:#,##0} giao dịch)";
            ws.Cell(totalRow, 8).FormulaA1 = $"=SUM(H{dataStart}:H{dataEnd})";
            ws.Cell(totalRow, 8).Style.NumberFormat.Format = CurrencyFormat;
            ws.Cell(totalRow, 9).FormulaA1 = $"=SUM(I{dataStart}:I{dataEnd})";
            ws.Cell(totalRow, 9).Style.NumberFormat.Format = CurrencyFormat;
            ws.Cell(totalRow, 10).FormulaA1 = $"=SUM(J{dataStart}:J{dataEnd})";
            ws.Cell(totalRow, 10).Style.NumberFormat.Format = CurrencyFormat;
            StyleTotalRow(ws.Range(totalRow, 1, totalRow, 11));
            ws.Row(totalRow).Height = 22;
        }

        ConfigurePrintAndWidths(ws, 11, [7, 26, 18, 15, 18, 22, 16, 20, 18, 20, 42]);
    }

    /// <summary>
    /// Writes a formula-driven <c>Tổng cộng</c> summary row for a 6-column breakdown table.
    /// </summary>
    /// <param name="ws">Target worksheet.</param>
    /// <param name="totalRow">1-based total row index.</param>
    /// <param name="startRow">First data row index.</param>
    /// <param name="endRow">Last data row index.</param>
    private static void WriteBreakdownTotalRow(IXLWorksheet ws, int totalRow, int startRow, int endRow)
    {
        ws.Cell(totalRow, 1).Value = "Tổng cộng";
        ws.Cell(totalRow, 2).FormulaA1 = $"=SUM(B{startRow}:B{endRow})";
        ws.Cell(totalRow, 2).Style.NumberFormat.Format = IntegerFormat;
        ws.Cell(totalRow, 3).FormulaA1 = $"=SUM(C{startRow}:C{endRow})";
        ws.Cell(totalRow, 3).Style.NumberFormat.Format = CurrencyFormat;
        ws.Cell(totalRow, 4).FormulaA1 = $"=SUM(D{startRow}:D{endRow})";
        ws.Cell(totalRow, 4).Style.NumberFormat.Format = CurrencyFormat;
        ws.Cell(totalRow, 5).FormulaA1 = $"=SUM(E{startRow}:E{endRow})";
        ws.Cell(totalRow, 5).Style.NumberFormat.Format = CurrencyFormat;
        ws.Cell(totalRow, 6).FormulaA1 = $"=IF(E{totalRow}=0,0,1)";
        ws.Cell(totalRow, 6).Style.NumberFormat.Format = PercentFormat;
        StyleTotalRow(ws.Range(totalRow, 1, totalRow, 6));
        ws.Row(totalRow).Height = 22;
    }

    /// <summary>
    /// Applies navy brand banner styling to a merged sheet title row.
    /// </summary>
    /// <param name="range">Target merged banner range.</param>
    /// <param name="fontSize">Font size in points.</param>
    /// <param name="rowHeight">Row height in points.</param>
    private static void ApplyBannerStyle(IXLRange range, double fontSize, double rowHeight)
    {
        range.Style.Fill.BackgroundColor = NavyHeader;
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Font.Bold = true;
        range.Style.Font.FontSize = fontSize;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        range.Worksheet.Row(range.FirstRow().RowNumber()).Height = rowHeight;
    }

    /// <summary>
    /// Writes a styled section header row and returns the next available row index.
    /// </summary>
    /// <param name="ws">Target worksheet.</param>
    /// <param name="row">1-based row index.</param>
    /// <param name="colSpan">Number of columns to merge across.</param>
    /// <param name="title">Section heading text.</param>
    /// <returns>Next 1-based row index below the section header.</returns>
    private static int WriteSectionHeader(IXLWorksheet ws, int row, int colSpan, string title)
    {
        var range = ws.Range(row, 1, row, colSpan);
        range.Merge().Value = title;
        range.Style.Fill.BackgroundColor = SectionHeaderBg;
        range.Style.Font.Bold = true;
        range.Style.Font.FontSize = 11.5;
        range.Style.Font.FontColor = NavyHeader;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
        range.Style.Border.BottomBorderColor = TableHeaderBg;
        ws.Row(row).Height = 24;
        return row + 1;
    }

    /// <summary>
    /// Populates and styles a sub-table header inside an existing column range.
    /// </summary>
    /// <param name="range">Target single-row range.</param>
    /// <param name="headers">Header titles left-to-right.</param>
    private static void WriteSubTableHeader(IXLRange range, IReadOnlyList<string> headers)
    {
        var startCol = range.RangeAddress.FirstAddress.ColumnNumber;
        var r = range.RangeAddress.FirstAddress.RowNumber;
        for (var i = 0; i < headers.Count; i++)
        {
            range.Worksheet.Cell(r, startCol + i).Value = headers[i];
        }
        range.Style.Fill.BackgroundColor = TableHeaderBg;
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Font.Bold = true;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.OutsideBorderColor = BorderColor;
        range.Style.Border.InsideBorderColor = BorderColor;
    }

    /// <summary>
    /// Writes and styles a full-width table header row starting at column A.
    /// </summary>
    /// <param name="ws">Target worksheet.</param>
    /// <param name="row">1-based header row index.</param>
    /// <param name="headers">Column header labels.</param>
    private static void WriteTableHeaderRow(IXLWorksheet ws, int row, IReadOnlyList<string> headers)
    {
        for (var i = 0; i < headers.Count; i++)
        {
            ws.Cell(row, i + 1).Value = headers[i];
        }

        var range = ws.Range(row, 1, row, headers.Count);
        range.Style.Fill.BackgroundColor = TableHeaderBg;
        range.Style.Font.FontColor = XLColor.White;
        range.Style.Font.Bold = true;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        range.Style.Alignment.WrapText = true;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.OutsideBorderColor = BorderColor;
        range.Style.Border.InsideBorderColor = BorderColor;
        ws.Row(row).Height = 24;
    }

    /// <summary>
    /// Applies background shading, vertical centering, and grid borders to a data row range.
    /// </summary>
    /// <param name="range">Target row range.</param>
    /// <param name="bg">Row fill color.</param>
    private static void StyleRangeRow(IXLRange range, XLColor bg)
    {
        range.Style.Fill.BackgroundColor = bg;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.OutsideBorderColor = BorderColor;
        range.Style.Border.InsideBorderColor = BorderColor;
    }

    /// <summary>
    /// Applies bold tinted summary styling and double bottom border to a total row.
    /// </summary>
    /// <param name="range">Target total row range.</param>
    private static void StyleTotalRow(IXLRange range)
    {
        range.Style.Fill.BackgroundColor = TotalRowBg;
        range.Style.Font.Bold = true;
        range.Style.Font.FontColor = TotalTextColor;
        range.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        range.Style.Border.TopBorder = XLBorderStyleValues.Thin;
        range.Style.Border.BottomBorder = XLBorderStyleValues.Double;
        range.Style.Border.LeftBorder = XLBorderStyleValues.Thin;
        range.Style.Border.RightBorder = XLBorderStyleValues.Thin;
        range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        range.Style.Border.TopBorderColor = TableHeaderBg;
        range.Style.Border.BottomBorderColor = TableHeaderBg;
        range.Style.Border.InsideBorderColor = BorderColor;
    }

    /// <summary>
    /// Writes a right-aligned formatted integer count into a cell.
    /// </summary>
    /// <param name="cell">Target worksheet cell.</param>
    /// <param name="value">Integer count value.</param>
    private static void SetIntCell(IXLCell cell, int value)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = IntegerFormat;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }

    /// <summary>
    /// Writes a right-aligned VND currency amount into a cell.
    /// </summary>
    /// <param name="cell">Target worksheet cell.</param>
    /// <param name="value">Amount in whole VND.</param>
    private static void SetCurrencyCell(IXLCell cell, long value)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = CurrencyFormat;
        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
    }

    /// <summary>
    /// Assigns a typed CLR value (numeric or text) to a ClosedXML cell.
    /// </summary>
    /// <param name="cell">Target worksheet cell.</param>
    /// <param name="value">Value to store.</param>
    private static void SetCellValue(IXLCell cell, object value)
    {
        switch (value)
        {
            case long l: cell.Value = l; break;
            case int i: cell.Value = i; break;
            case double d: cell.Value = d; break;
            case decimal m: cell.Value = m; break;
            default: cell.Value = value?.ToString() ?? string.Empty; break;
        }
    }

    /// <summary>
    /// Configures landscape fit-to-1-page-wide print settings and auto-fits column widths with minimum bounds.
    /// </summary>
    /// <param name="ws">Target worksheet.</param>
    /// <param name="columnCount">Number of columns used.</param>
    /// <param name="fallbackWidths">Minimum / fallback column widths.</param>
    private static void ConfigurePrintAndWidths(IXLWorksheet ws, int columnCount, double[] fallbackWidths)
    {
        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);

        for (var col = 1; col <= columnCount; col++)
        {
            var fallback = col - 1 < fallbackWidths.Length ? fallbackWidths[col - 1] : 16;
            try
            {
                ws.Column(col).AdjustToContents(1, 500, 8, 48);
                if (ws.Column(col).Width < fallback)
                {
                    ws.Column(col).Width = fallback;
                }
            }
            catch
            {
                ws.Column(col).Width = fallback;
            }
        }
    }

    /// <summary>
    /// Strips Excel-disallowed characters and enforces the 31-character worksheet name limit.
    /// </summary>
    /// <param name="name">Desired worksheet name.</param>
    /// <returns>Valid Excel worksheet name.</returns>
    private static string SanitizeSheetName(string name)
    {
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var cleaned = new string((name ?? "Sheet").Where(c => !invalid.Contains(c)).ToArray()).Trim();
        if (string.IsNullOrEmpty(cleaned)) cleaned = "Report";
        return cleaned.Length <= 31 ? cleaned : cleaned[..31];
    }

    /// <summary>
    /// Formats a 0–23 hour value into a localized range label such as <c>08:00–09:00</c>.
    /// </summary>
    /// <param name="peakHour">Peak hour integer, or <c>null</c>.</param>
    /// <returns>Formatted hour range or dash.</returns>
    private static string FormatPeakHour(int? peakHour) =>
        peakHour.HasValue
            ? $"{peakHour.Value:00}:00–{(peakHour.Value + 1) % 24:00}:00"
            : "–";

    /// <summary>
    /// Formats duration in minutes into Vietnamese hours/minutes text.
    /// </summary>
    /// <param name="minutes">Duration in minutes.</param>
    /// <returns>Formatted duration string.</returns>
    private static string FormatMinutes(double minutes)
    {
        var total = (int)Math.Round(minutes, MidpointRounding.AwayFromZero);
        var h = total / 60;
        var m = total % 60;
        if (h == 0) return $"{m} phút";
        return m == 0 ? $"{h} giờ" : $"{h}g {m}p";
    }

    /// <summary>
    /// Translates lot status enum names to Vietnamese display labels.
    /// </summary>
    /// <param name="status">Lot status string.</param>
    /// <returns>Localized status string.</returns>
    private static string LotStatusLabel(string status) =>
        status switch
        {
            "Open" => "Đang hoạt động",
            "Closed" => "Đóng cửa",
            "Maintenance" => "Bảo trì",
            _ => status
        };

    /// <summary>
    /// Translates payment method codes to Vietnamese labels matching the frontend dashboard.
    /// </summary>
    /// <param name="method">Payment method name.</param>
    /// <returns>Localized payment method label.</returns>
    private static string PaymentMethodLabel(string? method) =>
        method switch
        {
            "Wallet" => "Ví SPACEIN",
            "PayOs" => "PayOS",
            "Vnpay" => "VNPay",
            "Cash" => "Tiền mặt",
            _ => string.IsNullOrWhiteSpace(method) ? "Khác" : method
        };

    /// <summary>
    /// Renders a complete tariff table (all pricing parameters, effective period, and schedule notes)
    /// for a single <see cref="ReportPricingPolicyDto"/> version across columns A–F.
    /// </summary>
    /// <param name="ws">Target worksheet.</param>
    /// <param name="startRow">First 1-based row index to write at.</param>
    /// <param name="p">Tariff version snapshot to render.</param>
    /// <returns>Next 1-based row index below the rendered table.</returns>
    private static int WritePricingVersionTable(IXLWorksheet ws, int startRow, ReportPricingPolicyDto p)
    {
        var fromVn = FormatVnDateTime(p.EffectiveFromUtc);
        var bannerText = p.EffectiveUntilUtc.HasValue
            ? $"Bảng giá phiên bản v{p.Version} — Hiệu lực từ {fromVn} đến {FormatVnDateTime(p.EffectiveUntilUtc.Value)} (VN)"
            : $"Bảng giá phiên bản v{p.Version} — Áp dụng từ {fromVn} đến nay (VN)";

        var bannerRange = ws.Range(startRow, 1, startRow, 6);
        bannerRange.Merge().Value = bannerText;
        bannerRange.Style.Fill.BackgroundColor = MetaBg;
        bannerRange.Style.Font.Bold = true;
        bannerRange.Style.Font.FontColor = NavyHeader;
        bannerRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        bannerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        bannerRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        bannerRange.Style.Border.OutsideBorderColor = BorderColor;
        ws.Row(startRow).Height = 22;

        var headerRow = startRow + 1;
        WriteSubTableHeader(ws.Range(headerRow, 1, headerRow, 6), ["Hạng mục giá", "", "Mức áp dụng", "Đơn vị", "Chi tiết / Ghi chú", ""]);
        ws.Range(headerRow, 1, headerRow, 2).Merge();
        ws.Range(headerRow, 5, headerRow, 6).Merge();
        ws.Row(headerRow).Height = 22;

        var effectiveNote = p.EffectiveUntilUtc.HasValue
            ? $"Từ {fromVn} đến {FormatVnDateTime(p.EffectiveUntilUtc.Value)} (VN)"
            : $"Áp dụng từ {fromVn} (VN)";

        var tariffRows = new (string Item, object Value, string Format, string Unit, string Note, bool CenterValue)[]
        {
            ("Phiên bản & ngày áp dụng", $"v{p.Version}", "@", "Phiên bản", effectiveNote, true),
            ("Thời gian miễn phí (Grace)", p.GraceMinutes, IntegerFormat, "phút", "Miễn phí nếu thời gian gửi không vượt mức này", false),
            ("Bước làm tròn thời gian", p.RoundingMinutes, IntegerFormat, "phút", "Làm tròn lên theo bội số khi tính phí", false),
            ($"Block đầu ({p.FirstBlockMinutes} phút)", p.FirstBlockPrice, CurrencyFormat, "VND / lượt", $"Áp dụng cho {p.FirstBlockMinutes} phút đầu tiên", false),
            ("Giá mỗi giờ tiếp theo", p.HourlyPrice, CurrencyFormat, "VND / giờ", "Áp dụng sau block đầu trong 24 giờ đầu", false),
            ($"Block quá 24 giờ ({p.ExtendedBlockMinutes} phút)", p.ExtendedBlockPrice, CurrencyFormat, "VND / block", $"Áp dụng cho phần thời gian gửi vượt quá 24 giờ", false),
            ("Phí gửi qua đêm", p.OvernightFee, CurrencyFormat, "VND / đêm", $"Khung giờ qua đêm (VN): {p.OvernightStart:HH:mm} – {p.OvernightEnd:HH:mm}", false),
            ("Vé tháng", p.MonthlyFee, CurrencyFormat, "VND / tháng", "Cước thuê bao vé tháng", false),
            ("Hệ số giờ cao điểm", (double)p.PeakMultiplier, DecimalFormat, "x", $"Khung giờ cao điểm (VN): {p.PeakScheduleSummary}", false),
            ("Hệ số giá động tối đa", (double)p.MaxDynamicMultiplier, DecimalFormat, "x", "Trần hệ số giá động áp dụng cho bãi", false)
        };

        var dataStart = headerRow + 1;
        for (var i = 0; i < tariffRows.Length; i++)
        {
            var r = dataStart + i;
            var bg = i % 2 == 1 ? ZebraBg : XLColor.White;
            var entry = tariffRows[i];

            ws.Range(r, 1, r, 2).Merge().Value = entry.Item;
            ws.Cell(r, 1).Style.Font.Bold = true;

            var valueCell = ws.Cell(r, 3);
            SetCellValue(valueCell, entry.Value);
            valueCell.Style.NumberFormat.Format = entry.Format;
            valueCell.Style.Alignment.Horizontal = entry.CenterValue
                ? XLAlignmentHorizontalValues.Center
                : XLAlignmentHorizontalValues.Right;
            if (entry.CenterValue)
            {
                valueCell.Style.Font.Bold = true;
            }

            ws.Cell(r, 4).Value = entry.Unit;
            ws.Cell(r, 4).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            var noteRange = ws.Range(r, 5, r, 6);
            noteRange.Merge().Value = entry.Note;
            noteRange.Style.Font.FontColor = MutedText;
            noteRange.Style.Alignment.WrapText = true;

            StyleRangeRow(ws.Range(r, 1, r, 6), bg);
            ws.Row(r).Height = entry.Note.Length > 55 ? 30 : 20;
        }

        return dataStart + tariffRows.Length;
    }

    /// <summary>
    /// Formats a UTC timestamp in Vietnam local time (<c>dd/MM/yyyy HH:mm</c>).
    /// </summary>
    /// <param name="utcTime">UTC timestamp.</param>
    /// <returns>Formatted Vietnam local timestamp string.</returns>
    private static string FormatVnDateTime(DateTime utcTime) =>
        (DateTime.SpecifyKind(utcTime, DateTimeKind.Utc) + VietnamOffset).ToString("dd/MM/yyyy HH:mm");

    /// <summary>
    /// Translates detailed transaction and payment types to consolidated canonical Vietnamese labels
    /// aligned directly with actual <c>PaymentType</c> values.
    /// </summary>
    /// <param name="transactionType">Detailed transaction classification code.</param>
    /// <param name="paymentType">Raw payment type enum name.</param>
    /// <returns>Localized canonical transaction label.</returns>
    private static string TransactionTypeLabel(string? transactionType, string? paymentType) =>
        ExportLotDashboardReportHandler.NormalizeReportTransactionType(paymentType, transactionType) switch
        {
            "SessionFee" => "Gửi xe theo giờ",
            "BookingDeposit" => "Đặt chỗ theo giờ",
            "MonthlySubscription" => "Vé tháng",
            _ => "Khác"
        };

    /// <summary>
    /// Translates vehicle body/engine type codes to Vietnamese labels matching the frontend dashboard.
    /// </summary>
    /// <param name="vehicleType">Normalized vehicle/engine type code.</param>
    /// <returns>Localized vehicle category label.</returns>
    private static string VehicleTypeLabel(string? vehicleType)
    {
        var normalized = vehicleType?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalized)) return string.Empty;

        return normalized switch
        {
            "ev" or "electric" => "Ô tô · Điện",
            "hybrid" => "Ô tô · Hybrid",
            "gas/oil" or "gas" or "petrol" or "gasoline" => "Ô tô · Xăng",
            "car4" => "Ô tô 4 chỗ",
            "car7" => "Ô tô 7 chỗ",
            "suv" => "Ô tô SUV",
            "sedan" => "Ô tô Sedan",
            "hatchback" => "Ô tô Hatchback",
            "mpv" => "Ô tô MPV",
            "pickup" => "Ô tô bán tải",
            "car" or "oto" or "ô tô" => "Ô tô",
            "motorbike" or "motorcycle" or "moto" => "Xe máy",
            _ => vehicleType!.Trim()
        };
    }

    /// <summary>
    /// Resolves a vehicle license plate from structured metadata or falls back to regex extraction from order notes.
    /// </summary>
    /// <param name="payment">Payment record.</param>
    /// <returns>License plate string or dash (<c>–</c>).</returns>
    private static string ResolvePlate(DashboardPaymentItemDto payment)
    {
        if (!string.IsNullOrWhiteSpace(payment.VehiclePlate))
            return payment.VehiclePlate.Trim();

        if (!string.IsNullOrWhiteSpace(payment.OrderInfo))
        {
            var match = VietnamesePlateRegex.Match(payment.OrderInfo);
            if (match.Success) return match.Value.Trim().ToUpperInvariant();
        }

        return "–";
    }
}
