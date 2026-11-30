using System.Net;
using System.Net.Http.Headers;
using ClosedXML.Excel;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Parking.Application.DTOs;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.Enums;
using SmartParking.Parking.Tests.Infrastructure;

namespace SmartParking.Parking.Tests.ParkingLots;

/// <summary>
/// End-to-end API integration tests for Manager Dashboard export options and Excel download endpoints
/// running against the real ASP.NET Core host and EF Core SQL Server DbContext.
/// </summary>
[Collection(ParkingApiCollection.Name)]
public class ManagerDashboardExportApiTests : ParkingApiTestBase
{
    private sealed record CreatedIdData(Guid Id);

    public ManagerDashboardExportApiTests(ParkingApiFactory factory) : base(factory) { }

    /// <summary>
    /// Verifies export-options returns available years/months and all 3 export scopes succeed with HTTP 200 and valid .xlsx output.
    /// </summary>
    [Fact]
    public async Task ExportOptionsAndExcelDownload_AllScopes_ReturnValidWorkbookThroughRealDbContext()
    {
        var manager = NewManager();
        var lot = await CreateOkAsync(manager, $"Bãi Xuất Excel {Tag()}");

        var floor = (await PostAsync<CreatedIdData>($"{ManagerBase}/{lot.Id}/floors", new { floorNumber = 0, name = "Tầng trệt" }, manager)).Data!;
        var zone = (await PostAsync<CreatedIdData>($"{ManagerBase}/{lot.Id}/floors/{floor.Id}/zones", new { zoneCode = "A", zoneName = "Khu A" }, manager)).Data!;
        (await PostAsync<object>($"{ManagerBase}/{lot.Id}/zones/{zone.Id}/slots/bulk", new { count = 1 }, manager)).Status.Should().Be(HttpStatusCode.Created);

        await Factory.WithDbAsync(async db =>
        {
            var slot = await db.ParkingSlots.FirstAsync(s => s.ParkingLotId == lot.Id);

            var h2025In = SlotStatusHistory.Create(slot.Id, SlotStatus.Available, SlotStatus.Occupied, "In", "ApiTest", "51A-111.11");
            typeof(SlotStatusHistory).GetProperty(nameof(SlotStatusHistory.ChangedAt))!.SetValue(h2025In, new DateTime(2025, 5, 10, 2, 0, 0, DateTimeKind.Utc));
            var h2025Out = SlotStatusHistory.Create(slot.Id, SlotStatus.Occupied, SlotStatus.Available, "Out", "ApiTest", "51A-111.11");
            typeof(SlotStatusHistory).GetProperty(nameof(SlotStatusHistory.ChangedAt))!.SetValue(h2025Out, new DateTime(2025, 5, 10, 4, 0, 0, DateTimeKind.Utc));

            var h2026In = SlotStatusHistory.Create(slot.Id, SlotStatus.Available, SlotStatus.Occupied, "In", "ApiTest", "51K-222.22");
            typeof(SlotStatusHistory).GetProperty(nameof(SlotStatusHistory.ChangedAt))!.SetValue(h2026In, new DateTime(2026, 9, 15, 3, 0, 0, DateTimeKind.Utc));
            var h2026Out = SlotStatusHistory.Create(slot.Id, SlotStatus.Occupied, SlotStatus.Available, "Out", "ApiTest", "51K-222.22");
            typeof(SlotStatusHistory).GetProperty(nameof(SlotStatusHistory.ChangedAt))!.SetValue(h2026Out, new DateTime(2026, 9, 15, 5, 0, 0, DateTimeKind.Utc));

            db.SlotStatusHistories.AddRange(h2025In, h2025Out, h2026In, h2026Out);
            await db.SaveChangesAsync();
            return true;
        });

        try
        {
            var payments = new List<DashboardPaymentItemDto>
            {
                new(Guid.NewGuid(), "API-2026-01", 80_000, 0, "Wallet", "SessionFee", "S-2",
                    new DateTime(2026, 9, 15, 5, 5, 0, DateTimeKind.Utc), "Thu phí 51K-222.22", "51K-222.22", "ev", "HourlySession"),
                new(Guid.NewGuid(), "API-2025-01", 120_000, 20_000, "Cash", "SessionFee", "S-1",
                    new DateTime(2025, 5, 10, 4, 5, 0, DateTimeKind.Utc), "Thu phí 51A-111.11", "51A-111.11", "gas/oil", "ManualHourly")
            };

            Factory.RevenueGateway.SetRevenue(
                lot.Id,
                new DashboardRevenueDto(180_000, 0, 0, 0, 20_000, 2, [], [], AvailableYears: [2026, 2025], AvailableMonths: ["2026-09", "2025-05"]));

            Factory.RevenueGateway.SetRevenueReport(
                lot.Id,
                new LotRevenueReportDto(200_000, 20_000, 180_000, 2, [2026, 2025], [], [], payments, AvailableMonths: ["2026-09", "2025-05"]));

            // 1. Export options endpoint
            var optionsRes = await GetAsync<LotDashboardExportOptionsDto>($"{ManagerBase}/{lot.Id}/dashboard/export-options", manager);
            optionsRes.Status.Should().Be(HttpStatusCode.OK, optionsRes.Body);
            optionsRes.Data!.AvailableYears.Should().Equal(2026, 2025);
            optionsRes.Data.AvailableMonths.Should().Equal("2026-09", "2025-05");

            // 2. All-time export
            using (var reqAll = new HttpRequestMessage(HttpMethod.Get, $"{ManagerBase}/{lot.Id}/dashboard/export?scope=all"))
            {
                reqAll.Headers.Authorization = new AuthenticationHeaderValue("Bearer", manager.Token);
                var resAll = await Client.SendAsync(reqAll);
                resAll.StatusCode.Should().Be(HttpStatusCode.OK);
                resAll.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
                var bytes = await resAll.Content.ReadAsByteArrayAsync();
                using var wb = new XLWorkbook(new MemoryStream(bytes));
                wb.Worksheets.Select(w => w.Name).Should().Equal("Tổng quan", "Báo cáo 2026", "Giao dịch 2026", "Báo cáo 2025", "Giao dịch 2025");

                var report2026 = wb.Worksheet("Báo cáo 2026");
                var report2026Text = string.Join(" | ", report2026.CellsUsed().Select(c => c.GetString()));
                report2026Text.Should().Contain("Gửi xe theo giờ");
                report2026Text.Should().NotContain("Theo giờ (NV nhập)");
                report2026Text.Should().Contain("5. BẢNG GIÁ ÁP DỤNG TRONG KỲ");
                report2026Text.Should().Contain("Thời gian miễn phí (Grace)");
                report2026Text.Should().Contain("Bước làm tròn thời gian");
                report2026Text.Should().Contain("Block quá 24 giờ");
            }

            // 3. Single-year export
            using (var reqYear = new HttpRequestMessage(HttpMethod.Get, $"{ManagerBase}/{lot.Id}/dashboard/export?scope=year&year=2026"))
            {
                reqYear.Headers.Authorization = new AuthenticationHeaderValue("Bearer", manager.Token);
                var resYear = await Client.SendAsync(reqYear);
                resYear.StatusCode.Should().Be(HttpStatusCode.OK);
            }

            // 4. Single-month export
            using (var reqMonth = new HttpRequestMessage(HttpMethod.Get, $"{ManagerBase}/{lot.Id}/dashboard/export?scope=month&year=2026&month=9"))
            {
                reqMonth.Headers.Authorization = new AuthenticationHeaderValue("Bearer", manager.Token);
                var resMonth = await Client.SendAsync(reqMonth);
                resMonth.StatusCode.Should().Be(HttpStatusCode.OK);
            }
        }
        finally
        {
            Factory.RevenueGateway.Clear();
        }
    }
}
