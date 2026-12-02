using FluentAssertions;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Parking.Application.Interfaces;
using SmartParking.Parking.Infrastructure.Notifications;
using SmartParking.Parking.Infrastructure.Services;
using SmartParking.Shared.Grpc.Booking;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Parking.Tests.Infrastructure;

public class DashboardGrpcGatewayTests
{
    /// <summary>Wraps a response as an asynchronous unary call.</summary>
    /// <typeparam name="T">Response type.</typeparam>
    /// <param name="response">The response.</param>
    /// <returns>The completed RPC.</returns>
    private static AsyncUnaryCall<T> Reply<T>(T response) => new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), () => { });

    /// <summary>Checks booking snapshots skip malformed IDs and normalize or default timestamps.</summary>
    /// <returns>The gateway assertion task.</returns>
    [Fact]
    public async Task BookingSnapshot_MixedPayload_MapsValidSlotsAndTimestampFallbacks()
    {
        var lot = Guid.NewGuid(); var slot = Guid.NewGuid(); var fallback = Guid.NewGuid();
        var now = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var response = new GetLotLiveSlotBookingsResponse();
        response.Bookings.Add(new LiveSlotBookingItem { SlotId = "bad" });
        response.Bookings.Add(new LiveSlotBookingItem { SlotId = Guid.Empty.ToString() });
        response.Bookings.Add(new LiveSlotBookingItem { SlotId = slot.ToString(), Status = "Confirmed", StartTimeUtc = "2026-11-01T07:00:00+07:00", EndTimeUtc = now.AddHours(1).ToString("O"), HoldExpiresAtUtc = now.AddMinutes(15).ToString("O") });
        response.Bookings.Add(new LiveSlotBookingItem { SlotId = fallback.ToString(), Status = "Pending", StartTimeUtc = "bad", EndTimeUtc = "", HoldExpiresAtUtc = "bad" });
        using var cts = new CancellationTokenSource();
        var client = new Mock<BookingGrpc.BookingGrpcClient>();
        client.Setup(c => c.GetLotLiveSlotBookingsAsync(It.Is<GetLotLiveSlotBookingsRequest>(r => r.ParkingLotId == lot.ToString() && r.AsOfUtc == now.ToString("O")), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), cts.Token)).Returns(Reply(response));
        var result = await new BookingLotSnapshotGrpcGateway(client.Object, NullLogger<BookingLotSnapshotGrpcGateway>.Instance).GetLiveSlotBookingsAsync(lot, now, cts.Token);
        result.Should().HaveCount(2);
        result[0].SlotId.Should().Be(slot); result[0].Status.Should().Be("Confirmed");
        result[0].StartTimeUtc.Should().Be(now); result[0].EndTimeUtc.Should().Be(now.AddHours(1));
        result[0].HoldExpiresAtUtc.Should().Be(now.AddMinutes(15));
        result[1].StartTimeUtc.Should().Be(now); result[1].EndTimeUtc.Should().Be(now);
        result[1].HoldExpiresAtUtc.Should().Be(DateTime.MinValue);
        client.VerifyAll();
    }

    /// <summary>Checks dependency failures degrade gracefully while cancellation propagates.</summary>
    /// <param name="cancelled">Whether the RPC was cancelled.</param>
    /// <returns>The gateway assertion task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Gateways_RpcFailure_ReturnFallbackOrPropagateCancellation(bool cancelled)
    {
        Exception error = cancelled ? new OperationCanceledException() : new RpcException(new Status(StatusCode.Unavailable, "down"));
        var booking = new Mock<BookingGrpc.BookingGrpcClient>();
        booking.Setup(c => c.GetLotLiveSlotBookingsAsync(It.IsAny<GetLotLiveSlotBookingsRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>())).Throws(error);
        var payment = new Mock<PaymentGrpc.PaymentGrpcClient>();
        payment.Setup(c => c.GetLotRevenueAsync(It.IsAny<GetLotRevenueRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>())).Throws(error);
        var bookings = new BookingLotSnapshotGrpcGateway(booking.Object, NullLogger<BookingLotSnapshotGrpcGateway>.Instance);
        var revenue = new PaymentLotRevenueGrpcGateway(payment.Object, NullLogger<PaymentLotRevenueGrpcGateway>.Instance);
        if (cancelled)
        {
            await bookings.Invoking(g => g.GetLiveSlotBookingsAsync(Guid.NewGuid(), DateTime.UtcNow)).Should().ThrowAsync<OperationCanceledException>();
            await revenue.Invoking(g => g.GetLotRevenueAsync(Guid.NewGuid())).Should().ThrowAsync<OperationCanceledException>();
        }
        else
        {
            (await bookings.GetLiveSlotBookingsAsync(Guid.NewGuid(), DateTime.UtcNow)).Should().BeEmpty();
            (await revenue.GetLotRevenueAsync(Guid.NewGuid())).Should().BeNull();
        }
    }

    /// <summary>Checks revenue request bounds and mapping including malformed timestamps and payment IDs.</summary>
    /// <param name="bounded">Whether a date range is supplied.</param>
    /// <returns>The gateway assertion task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Revenue_Response_MapsTotalsBreakdownAndPayments(bool bounded)
    {
        var now = DateTime.UtcNow; var lot = Guid.NewGuid(); var id = Guid.NewGuid();
        var response = new GetLotRevenueResponse { TotalRevenue = 1000, MonthlyRevenue = 400, DailyRevenue = 100, RangeRevenue = 500, TotalRefunded = 20, TotalTransactions = 2 };
        response.ByMethod.Add(new PaymentMethodBreakdownItem { Method = "Wallet", Amount = 980, Count = 2 });
        response.DailyBreakdown.Add(new DailyRevenueItem { Date = "2026-11-01", NetRevenue = 980, RefundedAmount = 20, TransactionCount = 2 });
        response.ByPaymentType.Add(new PaymentTypeBreakdownItem { PaymentType = "HourlySession", Amount = 980, Count = 2 });
        response.Payments.Add(new LotPaymentItem { Id = id.ToString(), PaidAtUtc = "2026-11-01T07:00:00+07:00", Amount = 1000, RefundedAmount = 20, PaymentMethod = "Wallet", PaymentType = "SessionFee", OrderReferenceId = "order", TransactionReference = "TX", OrderInfo = "Parking", VehiclePlate = "51A12345", VehicleType = "ev", TransactionType = "HourlySession" });
        response.Payments.Add(new LotPaymentItem { Id = "invalid", PaidAtUtc = "bad" });
        using var cts = new CancellationTokenSource(); var client = new Mock<PaymentGrpc.PaymentGrpcClient>();
        client.Setup(c => c.GetLotRevenueAsync(It.Is<GetLotRevenueRequest>(r => r.ParkingLotId == lot.ToString() && r.RecentLimit == 7 && r.FromUtc == (bounded ? now.ToString("O") : "") && r.ToUtc == (bounded ? now.AddDays(1).ToString("O") : "")), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), cts.Token)).Returns(Reply(response));
        var result = await new PaymentLotRevenueGrpcGateway(client.Object, NullLogger<PaymentLotRevenueGrpcGateway>.Instance).GetLotRevenueAsync(lot, bounded ? now : null, bounded ? now.AddDays(1) : null, 7, cts.Token);
        result!.TotalRevenue.Should().Be(1000); result.MonthlyRevenue.Should().Be(400); result.DailyRevenue.Should().Be(100);
        result.RangeRevenue.Should().Be(500); result.TotalRefunded.Should().Be(20); result.TotalTransactions.Should().Be(2);
        result.ByMethod.Should().ContainSingle().Which.Method.Should().Be("Wallet");
        result.DailyBreakdown.Should().ContainSingle().Which.Should().Be(new SmartParking.Parking.Application.DTOs.DailyRevenueDto("2026-11-01", 980, 20, 2));
        result.ByPaymentType.Should().ContainSingle().Which.Should().Be(new SmartParking.Parking.Application.DTOs.RevenueByTypeDto("HourlySession", 980, 2));
        result.RecentPayments[0].Id.Should().Be(id); result.RecentPayments[0].VehicleType.Should().Be("ev");
        result.RecentPayments[0].PaidAtUtc.Should().Be(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
        result.RecentPayments[1].Id.Should().Be(Guid.Empty); result.RecentPayments[1].PaidAtUtc.Should().BeOnOrAfter(now);
        client.VerifyAll();
    }

    /// <summary>Checks report RPC request bounds and full period breakdown mapping.</summary>
    /// <returns>The report gateway assertion task.</returns>
    [Fact]
    public async Task RevenueReport_Response_MapsScopedBreakdownsAndYears()
    {
        var lot = Guid.NewGuid();
        var id = Guid.NewGuid();
        var from = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

        var response = new GetLotRevenueReportResponse
        {
            GrossRevenue = 500_000,
            TotalRefunded = 50_000,
            NetRevenue = 450_000,
            TotalTransactions = 1
        };
        response.AvailableYears.Add(2025);
        response.AvailableYears.Add(2026);
        response.AvailableMonths.Add("2025-05");
        response.AvailableMonths.Add("2026-01");
        response.ByMethod.Add(new ReportMethodBreakdownItem { Method = "PayOs", GrossAmount = 500_000, RefundedAmount = 50_000, NetAmount = 450_000, Count = 1 });
        response.ByTransactionType.Add(new ReportTransactionTypeBreakdownItem { TransactionType = "HourlyBooking", GrossAmount = 500_000, RefundedAmount = 50_000, NetAmount = 450_000, Count = 1 });
        response.Payments.Add(new LotPaymentItem { Id = id.ToString(), TransactionReference = "TX-RPT-1", Amount = 500_000, RefundedAmount = 50_000, PaymentMethod = "PayOs", PaymentType = "BookingDeposit", PaidAtUtc = "2026-01-10T03:00:00Z", TransactionType = "HourlyBooking" });

        var client = new Mock<PaymentGrpc.PaymentGrpcClient>();
        client.Setup(c => c.GetLotRevenueReportAsync(
                It.Is<GetLotRevenueReportRequest>(r => r.ParkingLotId == lot.ToString() && r.FromUtc == from.ToString("O") && r.ToUtc == to.ToString("O")),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(Reply(response));

        var result = await new PaymentLotRevenueGrpcGateway(client.Object, NullLogger<PaymentLotRevenueGrpcGateway>.Instance)
            .GetLotRevenueReportAsync(lot, from, to, CancellationToken.None);

        result.Should().NotBeNull();
        result!.GrossRevenue.Should().Be(500_000);
        result.TotalRefunded.Should().Be(50_000);
        result.NetRevenue.Should().Be(450_000);
        result.AvailableYears.Should().Equal(2026, 2025);
        result.AvailableMonths.Should().Equal("2026-01", "2025-05");
        result.ByMethod.Should().ContainSingle(m => m.Method == "PayOs" && m.NetAmount == 450_000);
        result.ByTransactionType.Should().ContainSingle(t => t.TransactionType == "HourlyBooking" && t.Count == 1);
        result.Payments.Should().ContainSingle(p => p.TransactionReference == "TX-RPT-1");
        client.VerifyAll();
    }

    /// <summary>Checks the registered placeholder logs the status change.</summary>
    /// <returns>The notification assertion task.</returns>
    [Fact]
    public async Task NoOpNotifier_StatusChanged_LogsLotAndCompletes()
    {
        var logger = new Mock<ILogger<NoOpLotStatusChangedNotifier>>(); var lot = Guid.NewGuid();
        await new NoOpLotStatusChangedNotifier(logger.Object).NotifyAsync(new LotStatusChange(lot, default, default, true, false, "reason", Guid.NewGuid(), DateTime.UtcNow));
        logger.Verify(l => l.Log(LogLevel.Information, It.IsAny<EventId>(), It.Is<It.IsAnyType>((state, _) => state.ToString()!.Contains(lot.ToString())), null, It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }
}
