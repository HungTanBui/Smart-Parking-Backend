using ClosedXML.Excel;
using FluentAssertions;
using Moq;
using SmartParking.Parking.Application.Common.Models.Exceptions;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Application.Features.Dashboard;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Domain.Interfaces;
using SmartParking.Parking.Domain.ValueObjects;
using SmartParking.Parking.Infrastructure.Services;

namespace SmartParking.Parking.Tests.Application;

/// <summary>
/// Unit tests for <see cref="ExportLotDashboardReportQueryValidator"/>,
/// <see cref="ExportLotDashboardReportHandler"/>, and <see cref="ClosedXmlDashboardExcelExporter"/>.
/// </summary>
public class ExportLotDashboardReportTests
{
    private readonly Mock<IParkingLotRepository> _lots = new();
    private readonly Mock<IParkingSlotRepository> _slots = new();
    private readonly Mock<ILotPricingRepository> _pricing = new();
    private readonly Mock<ILotRevenueGateway> _revenue = new();
    private readonly ClosedXmlDashboardExcelExporter _exporter = new();

    private static SlotStatusHistory MakeHistory(Guid slotId, SlotStatus oldStatus, SlotStatus newStatus, DateTime changedAtUtc)
    {
        var item = SlotStatusHistory.Create(slotId, oldStatus, newStatus, "Seeded", "Test", "51A-123.45");
        typeof(SlotStatusHistory).GetProperty(nameof(SlotStatusHistory.ChangedAt))!.SetValue(item, changedAtUtc);
        return item;
    }

    /// <summary>Verifies scope, year, and month validation rules.</summary>
    [Fact]
    public void Validator_ValidatesScopeYearAndMonth()
    {
        var validator = new ExportLotDashboardReportQueryValidator();
        var vnNow = DateTime.UtcNow.AddHours(7);

        validator.Validate(new ExportLotDashboardReportQuery(Guid.NewGuid(), "all")).IsValid.Should().BeTrue();
        validator.Validate(new ExportLotDashboardReportQuery(Guid.NewGuid(), "year", 2025)).IsValid.Should().BeTrue();
        validator.Validate(new ExportLotDashboardReportQuery(Guid.NewGuid(), "month", 2026, 1)).IsValid.Should().BeTrue();

        validator.Validate(new ExportLotDashboardReportQuery(Guid.NewGuid(), "week")).IsValid.Should().BeFalse();
        validator.Validate(new ExportLotDashboardReportQuery(Guid.NewGuid(), "year", 1999)).IsValid.Should().BeFalse();
        validator.Validate(new ExportLotDashboardReportQuery(Guid.NewGuid(), "year", vnNow.Year + 1)).IsValid.Should().BeFalse();
        validator.Validate(new ExportLotDashboardReportQuery(Guid.NewGuid(), "month", vnNow.Year, 13)).IsValid.Should().BeFalse();
    }

    /// <summary>
    /// Verifies All-Time export creates Tổng quan plus per-year Báo cáo and split Giao dịch sheets
    /// with SUM formulas, refund highlights, and none of the excluded hourly/daily/slot-status tables.
    /// </summary>
    [Fact]
    public async Task ExportAllTime_CreatesOverviewPerYearReportAndSplitTransactionSheets_WithoutExcludedTables()
    {
        var lot = ParkingLot.Create("bai-test", "Bãi Xe Trung Tâm", "123 Lê Lợi");
        var slotId = Guid.NewGuid();
        var policy = LotPricingPolicy.Create(lot.Id, 3, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), null, PricingTerms.Default);

        // Check-in + check-out in 2025 (UTC+7: 2025-05-10 08:00 -> 10:00) and 2026 (2026-08-15 09:00 -> 11:00)
        var history = new List<SlotStatusHistory>
        {
            MakeHistory(slotId, SlotStatus.Available, SlotStatus.Occupied, new DateTime(2025, 5, 10, 1, 0, 0, DateTimeKind.Utc)),
            MakeHistory(slotId, SlotStatus.Occupied, SlotStatus.Available, new DateTime(2025, 5, 10, 3, 0, 0, DateTimeKind.Utc)),
            MakeHistory(slotId, SlotStatus.Available, SlotStatus.Occupied, new DateTime(2026, 8, 15, 2, 0, 0, DateTimeKind.Utc)),
            MakeHistory(slotId, SlotStatus.Occupied, SlotStatus.Available, new DateTime(2026, 8, 15, 4, 0, 0, DateTimeKind.Utc))
        };

        var payments = new List<DashboardPaymentItemDto>
        {
            new(Guid.NewGuid(), "TXN-2026-01", 100_000, 20_000, "Wallet", "SessionFee", "S-1",
                new DateTime(2026, 8, 15, 4, 5, 0, DateTimeKind.Utc), "Thu phí gửi xe 51K-999.99", "51K-999.99", "ev", "HourlySession"),
            new(Guid.NewGuid(), "TXN-2025-01", 1_500_000, 0, "PayOs", "MonthlySubscription", "SUB-1",
                new DateTime(2025, 5, 10, 3, 5, 0, DateTimeKind.Utc), "Vé tháng 51A-111.11", "51A-111.11", "gas/oil", "MonthlySubscription")
        };

        var reportDto = new LotRevenueReportDto(
            GrossRevenue: 1_600_000,
            TotalRefunded: 20_000,
            NetRevenue: 1_580_000,
            TotalTransactions: 2,
            AvailableYears: [2026, 2025],
            ByMethod: [],
            ByTransactionType: [],
            Payments: payments);

        _lots.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slots.Setup(r => r.GetStatusHistoryOfLotAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(history);
        _pricing.Setup(r => r.GetByLotAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync([policy]);
        _revenue.Setup(r => r.GetLotRevenueReportAsync(lot.Id, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(reportDto);

        var handler = new ExportLotDashboardReportHandler(_lots.Object, _slots.Object, _pricing.Object, _exporter, _revenue.Object);
        var result = await handler.Handle(new ExportLotDashboardReportQuery(lot.Id, "all"), CancellationToken.None);

        result.FileName.Should().Be("bao-cao-bai-xe-trung-tam-toan-thoi-gian.xlsx");
        result.Content.Should().NotBeEmpty();

        using var stream = new MemoryStream(result.Content);
        using var wb = new XLWorkbook(stream);

        wb.Worksheets.Select(w => w.Name).Should().Equal(
            "Tổng quan",
            "Báo cáo 2026",
            "Giao dịch 2026",
            "Báo cáo 2025",
            "Giao dịch 2025");

        var report2026 = wb.Worksheet("Báo cáo 2026");
        var report2026Text = string.Join(" | ", report2026.CellsUsed().Select(c => c.GetString()));
        report2026Text.Should().Contain("TỔNG HỢP CHỈ SỐ ĐIỀU HÀNH");
        report2026Text.Should().Contain("HIỆU QUẢ HOẠT ĐỘNG THEO THÁNG");
        report2026Text.Should().Contain("CƠ CẤU DOANH THU THEO PHƯƠNG THỨC THANH TOÁN");
        report2026Text.Should().Contain("CƠ CẤU DOANH THU THEO LOẠI GIAO DỊCH");
        report2026Text.Should().Contain("BẢNG GIÁ ÁP DỤNG TRONG KỲ");

        // Excluded tables and removed KPI row must not exist anywhere in the report sheet
        report2026Text.Should().NotContain("00:00–01:00");
        report2026Text.Should().NotContain("Lượt vào / ra theo giờ");
        report2026Text.Should().NotContain("Lượt vào / ra theo ngày");
        report2026Text.Should().NotContain("Tình trạng chỗ đỗ");
        report2026Text.Should().NotContain("Theo tầng");
        report2026Text.Should().NotContain("Theo loại ô");
        report2026Text.Should().NotContain("Kênh thanh toán tích hợp");
        report2026Text.Should().NotContain("Payment Service (gRPC)");

        // Monthly table uses SUM formulas
        report2026.CellsUsed().Any(c => c.HasFormula && c.FormulaA1.Contains("SUM(")).Should().BeTrue();

        // Split transaction sheet contains full 11 columns & refund row highlight
        var tx2026 = wb.Worksheet("Giao dịch 2026");
        tx2026.Cell(4, 2).GetString().Should().Be("Mã giao dịch");
        tx2026.Cell(5, 2).GetString().Should().Be("TXN-2026-01");
        tx2026.Cell(5, 4).GetString().Should().Be("51K-999.99");
        tx2026.Cell(5, 5).GetString().Should().Be("Ô tô · Điện");
        tx2026.Cell(5, 6).GetString().Should().Be("Gửi xe theo giờ");
        tx2026.Cell(5, 7).GetString().Should().Be("Ví SPACEIN");
        tx2026.Cell(5, 8).GetDouble().Should().Be(100_000);
        tx2026.Cell(5, 9).GetDouble().Should().Be(20_000);
        tx2026.Cell(5, 10).FormulaA1.Should().Be("MAX(0,H5-I5)");
        tx2026.Cell(6, 10).FormulaA1.Should().Be("SUM(J5:J5)");
    }

    /// <summary>Verifies Month scope exports Tháng MM-YYYY and Giao dịch MM-YYYY sheets accurately.</summary>
    [Fact]
    public async Task ExportMonth_CreatesMonthAndSplitTransactionSheets()
    {
        var lot = ParkingLot.Create("lot-b", "Bãi B", "45 Hai Bà Trưng");
        _lots.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slots.Setup(r => r.GetStatusHistoryOfLotAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _pricing.Setup(r => r.GetByLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _revenue.Setup(r => r.GetLotRevenueReportAsync(lot.Id, It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotRevenueReportDto(0, 0, 0, 0, [], [], [], []));

        var handler = new ExportLotDashboardReportHandler(_lots.Object, _slots.Object, _pricing.Object, _exporter, _revenue.Object);
        var result = await handler.Handle(new ExportLotDashboardReportQuery(lot.Id, "month", 2026, 9), CancellationToken.None);

        result.FileName.Should().Be("bao-cao-bai-b-2026-09.xlsx");
        using var stream = new MemoryStream(result.Content);
        using var wb = new XLWorkbook(stream);
        wb.Worksheets.Select(w => w.Name).Should().Equal("Tháng 09-2026", "Giao dịch 09-2026");

        var txSheet = wb.Worksheet("Giao dịch 09-2026");
        txSheet.Cell(5, 1).GetString().Should().Contain("Không có giao dịch");
    }

    /// <summary>Throws NotFoundException when the parking lot does not exist.</summary>
    [Fact]
    public async Task ExportUnknownLot_ThrowsNotFound()
    {
        _lots.Setup(r => r.GetSummaryAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParkingLot?)null);

        var handler = new ExportLotDashboardReportHandler(_lots.Object, _slots.Object, _pricing.Object, _exporter, _revenue.Object);
        await handler.Invoking(h => h.Handle(new ExportLotDashboardReportQuery(Guid.NewGuid(), "all"), CancellationToken.None))
            .Should().ThrowAsync<NotFoundException>();
    }

    /// <summary>Verifies export options merge distinct VN-time years and months across history and payments.</summary>
    [Fact]
    public async Task ExportOptionsHandler_MergesHistoryAndPaymentYearsAndMonthsDescending()
    {
        var lot = ParkingLot.Create("lot-opt", "Bãi Option", "12 Nguyễn Huệ");
        _lots.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slots.Setup(r => r.GetStatusHistoryTimestampsOfLotAsync(lot.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new DateTime(2024, 12, 31, 18, 0, 0, DateTimeKind.Utc), // 2025-01-01 01:00 VN
                new DateTime(2025, 5, 10, 4, 0, 0, DateTimeKind.Utc)
            ]);
        _revenue.Setup(r => r.GetLotRevenueAsync(lot.Id, null, null, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DashboardRevenueDto(
                100_000, 0, 0, 100_000, 0, 1, [], [],
                AvailableYears: [2026, 2025],
                AvailableMonths: ["2026-09", "2025-05"]));

        var handler = new GetLotDashboardExportOptionsHandler(_lots.Object, _slots.Object, _revenue.Object);
        var options = await handler.Handle(new GetLotDashboardExportOptionsQuery(lot.Id), CancellationToken.None);

        options.AvailableYears.Should().Equal(2026, 2025);
        options.AvailableMonths.Should().Equal("2026-09", "2025-05", "2025-01");
    }

    /// <summary>
    /// Verifies Section 4 and the split transaction sheet consolidate all granular types straight into
    /// the 3 actual business categories derived from PaymentType (Vé tháng, Gửi xe theo giờ, Đặt chỗ theo giờ).
    /// </summary>
    [Fact]
    public async Task ExportReport_ConsolidatesTransactionTypesDirectlyFromPaymentTypes()
    {
        var lot = ParkingLot.Create("lot-tx", "Bãi Loại GD", "99 Pasteur");
        var v1 = LotPricingPolicy.CreateDefault(lot.Id, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), null);

        var payments = new List<DashboardPaymentItemDto>
        {
            new(Guid.NewGuid(), "TXN-1", 1_500_000, 0, "Wallet", "MonthlySubscription", "SUB-1",
                new DateTime(2026, 5, 1, 3, 0, 0, DateTimeKind.Utc), "Gia hạn vé tháng", "51A-100.01", "ev", "MonthlyRenewal"),
            new(Guid.NewGuid(), "TXN-2", 900_000, 0, "PayOs", "BookingDeposit", "BK-1",
                new DateTime(2026, 5, 2, 3, 0, 0, DateTimeKind.Utc), "Đặt chỗ tháng", "51A-100.02", "gas/oil", "MonthlyBooking"),
            new(Guid.NewGuid(), "TXN-3", 1_600_000, 0, "Vnpay", "MonthlySubscription", "SUB-2",
                new DateTime(2026, 5, 3, 3, 0, 0, DateTimeKind.Utc), "Mua vé tháng", "51A-100.03", "hybrid", "MonthlySubscription"),
            new(Guid.NewGuid(), "TXN-4", 120_000, 0, "Cash", "SessionFee", "SES-1",
                new DateTime(2026, 5, 4, 3, 0, 0, DateTimeKind.Utc), "Gửi qua đêm", "51A-100.04", "ev", "OvernightSession"),
            new(Guid.NewGuid(), "TXN-5", 60_000, 0, "Cash", "SessionFee", "SES-2",
                new DateTime(2026, 5, 5, 3, 0, 0, DateTimeKind.Utc), "Thu thủ công", "51A-100.05", "car", "ManualHourly"),
            new(Guid.NewGuid(), "TXN-6", 80_000, 0, "Wallet", "SessionFee", "SES-3",
                new DateTime(2026, 5, 6, 3, 0, 0, DateTimeKind.Utc), "Gửi theo giờ", "51A-100.06", "car", "HourlySession"),
            new(Guid.NewGuid(), "TXN-7", 50_000, 0, "Wallet", "DebtSettlement", "DEB-1",
                new DateTime(2026, 5, 7, 3, 0, 0, DateTimeKind.Utc), "Thanh toán nợ", "51A-100.07", "car", "DebtSettlement"),
            new(Guid.NewGuid(), "TXN-8", 70_000, 20_000, "PayOs", "BookingDeposit", "BK-2",
                new DateTime(2026, 5, 8, 3, 0, 0, DateTimeKind.Utc), "Đặt chỗ theo giờ", "51A-100.08", "car", "HourlyBooking")
        };

        _lots.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slots.Setup(r => r.GetStatusHistoryOfLotAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _pricing.Setup(r => r.GetByLotAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync([v1]);
        _revenue.Setup(r => r.GetLotRevenueReportAsync(lot.Id, It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotRevenueReportDto(4_380_000, 20_000, 4_360_000, 8, [2026], [], [], payments));

        var handler = new ExportLotDashboardReportHandler(_lots.Object, _slots.Object, _pricing.Object, _exporter, _revenue.Object);
        var result = await handler.Handle(new ExportLotDashboardReportQuery(lot.Id, "year", 2026), CancellationToken.None);

        using var wb = new XLWorkbook(new MemoryStream(result.Content));
        var reportWs = wb.Worksheet("Báo cáo 2026");
        var txWs = wb.Worksheet("Giao dịch 2026");

        var reportText = string.Join(" | ", reportWs.CellsUsed().Select(c => c.GetString()));
        foreach (var forbidden in new[] { "Gia hạn vé tháng", "Đặt chỗ tháng", "Gửi qua đêm", "Thanh toán nợ", "Theo giờ (NV nhập)" })
        {
            reportText.Should().NotContain(forbidden);
        }

        // Locate Section 4 data rows in Báo cáo 2026
        var sec4HeaderRow = reportWs.CellsUsed()
            .First(c => c.GetString().StartsWith("4. CƠ CẤU DOANH THU THEO LOẠI GIAO DỊCH", StringComparison.Ordinal))
            .Address.RowNumber + 1;
        var rowLabels = new Dictionary<string, (int Count, double Gross, double Net)>();
        for (var r = sec4HeaderRow + 1; ; r++)
        {
            var label = reportWs.Cell(r, 1).GetString();
            if (label == "Tổng cộng") break;
            rowLabels[label] = (
                (int)reportWs.Cell(r, 2).GetDouble(),
                reportWs.Cell(r, 3).GetDouble(),
                reportWs.Cell(r, 5).GetDouble());
        }

        rowLabels.Keys.Should().BeEquivalentTo(["Vé tháng", "Gửi xe theo giờ", "Đặt chỗ theo giờ"]);
        rowLabels["Vé tháng"].Should().Be((3, 4_000_000d, 4_000_000d));
        rowLabels["Gửi xe theo giờ"].Should().Be((4, 310_000d, 310_000d));
        rowLabels["Đặt chỗ theo giờ"].Should().Be((1, 70_000d, 50_000d));

        var txTypes = Enumerable.Range(5, 8).Select(r => txWs.Cell(r, 6).GetString()).ToList();
        txTypes.Should().OnlyContain(t => t == "Vé tháng" || t == "Gửi xe theo giờ" || t == "Đặt chỗ theo giờ");
        txTypes.Count(t => t == "Vé tháng").Should().Be(3);
        txTypes.Count(t => t == "Gửi xe theo giờ").Should().Be(4);
        txTypes.Count(t => t == "Đặt chỗ theo giờ").Should().Be(1);
    }

    /// <summary>
    /// Verifies Section 5 renders the full price table (all tariff fields + VN active dates)
    /// and appends additional complete tables when price versions changed within the exported month/year.
    /// </summary>
    [Fact]
    public async Task ExportReport_IncludesFullPricingTableAndAddsTableWhenVersionChangesInPeriod()
    {
        var lot = ParkingLot.Create("lot-price", "Bãi Đổi Giá", "10 Lê Duẩn");
        var v1 = LotPricingPolicy.CreateDefault(lot.Id, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), null);
        var v2Terms = PricingTerms.Default with
        {
            GraceMinutes = 20,
            RoundingMinutes = 30,
            FirstBlockMinutes = 120,
            FirstBlockPrice = 40_000,
            HourlyPrice = 15_000,
            ExtendedBlockMinutes = 720,
            ExtendedBlockPrice = 95_000,
            OvernightFee = 65_000,
            MonthlyFee = 1_850_000,
            PeakMultiplier = 1.3m,
            MaxDynamicMultiplier = 1.5m,
            PeakWindows = [new PeakWindow(new TimeOnly(8, 0), new TimeOnly(10, 0), PeakDays.Weekdays, 1.3m)]
        };
        var v2 = LotPricingPolicy.Create(lot.Id, 2, new DateTime(2026, 6, 15, 1, 0, 0, DateTimeKind.Utc), null, v2Terms);

        _lots.Setup(r => r.GetSummaryAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync(lot);
        _slots.Setup(r => r.GetStatusHistoryOfLotAsync(lot.Id, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _pricing.Setup(r => r.GetByLotAsync(lot.Id, It.IsAny<CancellationToken>())).ReturnsAsync([v2, v1]);
        _revenue.Setup(r => r.GetLotRevenueReportAsync(lot.Id, It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LotRevenueReportDto(0, 0, 0, 0, [], [], [], []));

        var handler = new ExportLotDashboardReportHandler(_lots.Object, _slots.Object, _pricing.Object, _exporter, _revenue.Object);

        // June 2026 contains a price version change from v1 to v2 on 15/06/2026 08:00 VN
        var juneResult = await handler.Handle(new ExportLotDashboardReportQuery(lot.Id, "month", 2026, 6), CancellationToken.None);
        using (var juneWb = new XLWorkbook(new MemoryStream(juneResult.Content)))
        {
            var juneWs = juneWb.Worksheet("Tháng 06-2026");
            var juneText = string.Join(" | ", juneWs.CellsUsed().Select(c => c.GetString()));

            juneText.Should().Contain("5. BẢNG GIÁ ÁP DỤNG TRONG KỲ (2 phiên bản)");
            juneText.Should().Contain("Bảng giá phiên bản v1");
            juneText.Should().Contain("Bảng giá phiên bản v2");
            juneText.Should().Contain("15/06/2026 08:00");
            juneText.Should().Contain("Thời gian miễn phí (Grace)");
            juneText.Should().Contain("Bước làm tròn thời gian");
            juneText.Should().Contain("Block quá 24 giờ (720 phút)");
            juneText.Should().Contain("Khung giờ qua đêm (VN): 22:00 – 06:00");
            juneText.Should().Contain("08:00–10:00 (Thứ 2 – Thứ 6, ×1.3)");
            juneText.Should().Contain("Hệ số giá động tối đa");

            juneWs.CellsUsed().Any(c => c.DataType == XLDataType.Number && c.GetDouble() == 95_000).Should().BeTrue();
            juneWs.CellsUsed().Any(c => c.DataType == XLDataType.Number && c.GetDouble() == 1_850_000).Should().BeTrue();
        }

        // Year 2025 only had v1 active
        var year2025Result = await handler.Handle(new ExportLotDashboardReportQuery(lot.Id, "year", 2025), CancellationToken.None);
        using (var y25Wb = new XLWorkbook(new MemoryStream(year2025Result.Content)))
        {
            var y25Ws = y25Wb.Worksheet("Báo cáo 2025");
            var y25Text = string.Join(" | ", y25Ws.CellsUsed().Select(c => c.GetString()));

            y25Text.Should().Contain("5. BẢNG GIÁ ÁP DỤNG TRONG KỲ");
            y25Text.Should().NotContain("2 phiên bản");
            y25Text.Should().Contain("Bảng giá phiên bản v1");
            y25Text.Should().NotContain("Bảng giá phiên bản v2");
        }
    }
}
