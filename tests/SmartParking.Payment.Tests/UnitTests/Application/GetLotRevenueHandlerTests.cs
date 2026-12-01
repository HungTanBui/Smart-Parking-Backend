using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class GetLotRevenueHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock = new();
    private readonly Mock<IWalletRepository> _walletRepoMock = new();
    private readonly Mock<IBookingServiceGateway> _bookingGatewayMock = new();
    private readonly Mock<ISessionGateway> _sessionGatewayMock = new();
    private readonly GetLotRevenueHandler _handler;

    public GetLotRevenueHandlerTests()
    {
        _handler = new GetLotRevenueHandler(
            _paymentRepoMock.Object,
            _walletRepoMock.Object,
            _bookingGatewayMock.Object,
            _sessionGatewayMock.Object,
            NullLogger<GetLotRevenueHandler>.Instance);
    }

    [Fact]
    public async Task Handle_ComputesBucketsNetsRefundsAndCapsRecentPayments()
    {
        var lotId = Guid.NewGuid();
        var bookingId = Guid.NewGuid().ToString();
        var sessionId = Guid.NewGuid().ToString();

        _bookingGatewayMock
            .Setup(g => g.GetLotOrderReferenceDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new BookingOrderReferenceMetadata(bookingId, "51A-111.11", "ev", "HourlyBooking")]);
        _sessionGatewayMock
            .Setup(g => g.GetLotSessionDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SessionReferenceMetadata(sessionId, "51G-222.22", "Car", "gas/oil", EntryAutoAccepted: false, HasReservation: false)]);

        var vnOffset = TimeSpan.FromHours(7);
        var vnNow = DateTime.UtcNow.Add(vnOffset);
        var vnTodayStartUtc = new DateTime(vnNow.Year, vnNow.Month, vnNow.Day, 0, 0, 0, DateTimeKind.Utc).Subtract(vnOffset);
        var vnMonthStartUtc = new DateTime(vnNow.Year, vnNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).Subtract(vnOffset);

        var todayTime = vnTodayStartUtc.AddMinutes(30);
        var earlierThisMonth = vnTodayStartUtc.AddDays(-1);
        if (earlierThisMonth < vnMonthStartUtc)
        {
            earlierThisMonth = vnMonthStartUtc.AddMinutes(10);
        }

        var prevMonthTime = vnMonthStartUtc.AddDays(-3);

        var txTodayWallet = PaymentTransaction.Create("WAL-TODAY", 100_000m, "Booking deposit", PaymentMethod.Wallet, PaymentType.BookingDeposit, bookingId);
        txTodayWallet.MarkAsCompleted(null, null, null, null, null, todayTime);

        var txMonthCash = PaymentTransaction.Create("CASH-MONTH", 80_000m, "Session cash", PaymentMethod.Cash, PaymentType.SessionFee, sessionId, lotId: lotId);
        txMonthCash.MarkAsCompleted(null, null, null, null, null, earlierThisMonth);

        var txOldPayOs = PaymentTransaction.Create("PAYOS-OLD", 50_000m, "Old booking", PaymentMethod.PayOs, PaymentType.BookingDeposit, bookingId);
        txOldPayOs.MarkAsCompleted(null, null, null, null, null, prevMonthTime);

        _paymentRepoMock
            .Setup(r => r.GetCompletedRevenuePaymentsForLotAsync(
                lotId,
                It.Is<IReadOnlyCollection<string>>(ids => ids.Contains(bookingId) && ids.Contains(sessionId)),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([txTodayWallet, txMonthCash, txOldPayOs]);

        _walletRepoMock
            .Setup(r => r.GetRefundedAmountsByReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { ["WAL-TODAY"] = 25_000L });

        _paymentRepoMock
            .Setup(r => r.GetRefundedAmountsByTransactionReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { ["PAYOS-OLD"] = 10_000L });

        // Exclusive upper bound at earlierThisMonth: should exclude txTodayWallet (if same day, todayTime > earlierThisMonth unless day 1)
        var rangeFrom = prevMonthTime.AddHours(-1);
        var rangeToExclusive = earlierThisMonth.AddMinutes(1);

        var result = await _handler.Handle(
            new GetLotRevenueQuery(lotId, FromUtc: rangeFrom, ToUtc: rangeToExclusive, RecentLimit: 2),
            CancellationToken.None);

        // Net amounts: WAL-TODAY = 75,000; CASH-MONTH = 80,000; PAYOS-OLD = 40,000 => Total = 195,000
        result.TotalRevenue.Should().Be(195_000);
        result.TotalRefunded.Should().Be(35_000);
        result.TotalTransactions.Should().Be(3);

        // Today bucket only gets WAL-TODAY (75k) unless earlierThisMonth fell on today (day 1 morning)
        var expectedDaily = earlierThisMonth >= vnTodayStartUtc ? 155_000L : 75_000L;
        result.DailyRevenue.Should().Be(expectedDaily);
        result.MonthlyRevenue.Should().Be(155_000);

        // Exclusive upper bound: excludes txTodayWallet when todayTime >= rangeToExclusive
        var expectedRange = todayTime < rangeToExclusive ? 195_000L : 120_000L;
        result.RangeRevenue.Should().Be(expectedRange);

        result.ByMethod.Should().Contain(m => m.Method == "Wallet" && m.Amount == 75_000 && m.Count == 1);
        result.ByMethod.Should().Contain(m => m.Method == "Cash" && m.Amount == 80_000 && m.Count == 1);
        result.ByMethod.Should().Contain(m => m.Method == "PayOs" && m.Amount == 40_000 && m.Count == 1);
        result.ByMethod.Should().Contain(m => m.Method == "Vnpay" && m.Amount == 0 && m.Count == 0);

        result.Payments.Should().HaveCount(2);
        result.Payments[0].PaidAtUtc.Should().BeOnOrAfter(result.Payments[1].PaidAtUtc);
        result.Payments[0].VehiclePlate.Should().Be("51A-111.11");
        result.Payments[0].VehicleType.Should().Be("ev");
        result.Payments[0].TransactionType.Should().Be("HourlyBooking");
        result.Payments[1].VehiclePlate.Should().Be("51G-222.22");
        result.Payments[1].VehicleType.Should().Be("gas/oil");
        result.Payments[1].TransactionType.Should().Be("ManualHourly");
    }

    [Fact]
    public async Task Handle_WhenBookingGatewayFailsNonCancellation_StillCollectsSessionAndDirectLotRevenue()
    {
        var lotId = Guid.NewGuid();
        var sessionId = Guid.NewGuid().ToString();

        _bookingGatewayMock
            .Setup(g => g.GetLotOrderReferenceDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Booking gRPC down"));
        _sessionGatewayMock
            .Setup(g => g.GetLotSessionDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SessionReferenceMetadata(sessionId, "51K-333.44", "Car", "hybrid", EntryAutoAccepted: true, HasReservation: false)]);

        var txCash = PaymentTransaction.Create("CASH-SESSION-1", 60_000m, "Session cash", PaymentMethod.Cash, PaymentType.SessionFee, sessionId, lotId: lotId);
        txCash.MarkAsCompleted(null, null, null, null, null, DateTime.UtcNow);

        _paymentRepoMock
            .Setup(r => r.GetCompletedRevenuePaymentsForLotAsync(
                lotId,
                It.Is<IReadOnlyCollection<string>>(ids => ids.Count == 1 && ids.Contains(sessionId)),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync([txCash]);

        _walletRepoMock
            .Setup(r => r.GetRefundedAmountsByReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());
        _paymentRepoMock
            .Setup(r => r.GetRefundedAmountsByTransactionReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());

        var result = await _handler.Handle(new GetLotRevenueQuery(lotId), CancellationToken.None);

        result.TotalRevenue.Should().Be(60_000);
        result.TotalTransactions.Should().Be(1);
    }

    [Fact]
    public async Task Handle_WhenCancelled_PropagatesOperationCanceledException()
    {
        var lotId = Guid.NewGuid();
        _bookingGatewayMock
            .Setup(g => g.GetLotOrderReferenceDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());
        _sessionGatewayMock
            .Setup(g => g.GetLotSessionDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var act = async () => await _handler.Handle(new GetLotRevenueQuery(lotId), CancellationToken.None);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Handle_ExtractsPlateVehicleTypeAndTransactionTypeFromOrderInfoFallback()
    {
        var lotId = Guid.NewGuid();
        _bookingGatewayMock
            .Setup(g => g.GetLotOrderReferenceDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _sessionGatewayMock
            .Setup(g => g.GetLotSessionDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var now = DateTime.UtcNow;
        var txEv = PaymentTransaction.Create("DEMO-1", 60_000m, "Đặt chỗ theo giờ Ô EV03 · 51K-701.25 · Ô tô (Điện)", PaymentMethod.PayOs, PaymentType.BookingDeposit, "DEMO-ORD-1", lotId: lotId);
        txEv.MarkAsCompleted(null, null, null, null, null, now);

        var txManual = PaymentTransaction.Create("DEMO-2", 35_000m, "Thu thủ công tại cổng ra 51G-661.20 · Ô tô (Xăng)", PaymentMethod.Cash, PaymentType.SessionFee, "DEMO-ORD-2", lotId: lotId);
        txManual.MarkAsCompleted(null, null, null, null, null, now.AddMinutes(-5));

        var txRenewal = PaymentTransaction.Create("DEMO-3", 1_500_000m, "Gia hạn vé tháng 61A-245.90 · Ô tô (Hybrid)", PaymentMethod.Vnpay, PaymentType.MonthlySubscription, "DEMO-ORD-3", lotId: lotId);
        txRenewal.MarkAsCompleted(null, null, null, null, null, now.AddMinutes(-10));

        _paymentRepoMock
            .Setup(r => r.GetCompletedRevenuePaymentsForLotAsync(lotId, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([txEv, txManual, txRenewal]);
        _walletRepoMock
            .Setup(r => r.GetRefundedAmountsByReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());
        _paymentRepoMock
            .Setup(r => r.GetRefundedAmountsByTransactionReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());

        var result = await _handler.Handle(new GetLotRevenueQuery(lotId), CancellationToken.None);

        result.Payments.Should().HaveCount(3);
        result.Payments[0].Should().Match<LotPaymentRecord>(p =>
            p.VehiclePlate == "51K-701.25" && p.VehicleType == "ev" && p.TransactionType == "HourlyBooking");
        result.Payments[1].Should().Match<LotPaymentRecord>(p =>
            p.VehiclePlate == "51G-661.20" && p.VehicleType == "gas/oil" && p.TransactionType == "ManualHourly");
        result.Payments[2].Should().Match<LotPaymentRecord>(p =>
            p.VehiclePlate == "61A-245.90" && p.VehicleType == "hybrid" && p.TransactionType == "MonthlyRenewal");
        result.AvailableYears.Should().NotBeNull().And.Contain(DateTime.UtcNow.AddHours(7).Year);
    }

    [Fact]
    public async Task ReportHandler_ScopesToRequestedWindow_AndDoesNotCapTransactions()
    {
        var lotId = Guid.NewGuid();
        _bookingGatewayMock
            .Setup(g => g.GetLotOrderReferenceDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _sessionGatewayMock
            .Setup(g => g.GetLotSessionDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var txs = new List<PaymentTransaction>();
        // 205 payments in 2025 (UTC+7) to verify no 200-row cap
        for (var i = 0; i < 205; i++)
        {
            var tx = PaymentTransaction.Create(
                $"TX-2025-{i:000}",
                50_000m,
                $"Gui xe {i:000} · 51A-100.01 · Ô tô (Xăng)",
                i % 2 == 0 ? PaymentMethod.Wallet : PaymentMethod.PayOs,
                PaymentType.SessionFee,
                $"SES-2025-{i:000}",
                lotId: lotId);
            tx.MarkAsCompleted(null, null, null, null, null, new DateTime(2025, 6, 15, 2, 0, 0, DateTimeKind.Utc).AddMinutes(i));
            txs.Add(tx);
        }

        // 1 payment in 2026 (UTC+7)
        var tx2026 = PaymentTransaction.Create(
            "TX-2026-001",
            1_500_000m,
            "Gia hạn vé tháng 51K-888.88 · Ô tô (Điện)",
            PaymentMethod.Vnpay,
            PaymentType.MonthlySubscription,
            "SUB-2026-001",
            lotId: lotId);
        tx2026.MarkAsCompleted(null, null, null, null, null, new DateTime(2026, 3, 10, 5, 0, 0, DateTimeKind.Utc));
        txs.Add(tx2026);

        _paymentRepoMock
            .Setup(r => r.GetCompletedRevenuePaymentsForLotAsync(lotId, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(txs);
        _walletRepoMock
            .Setup(r => r.GetRefundedAmountsByReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { ["TX-2025-000"] = 20_000L });
        _paymentRepoMock
            .Setup(r => r.GetRefundedAmountsByTransactionReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());

        var reportHandler = new GetLotRevenueReportHandler(
            _paymentRepoMock.Object,
            _walletRepoMock.Object,
            _bookingGatewayMock.Object,
            _sessionGatewayMock.Object,
            NullLogger<GetLotRevenueReportHandler>.Instance);

        // Year 2025 VN = [2024-12-31 17:00Z, 2025-12-31 17:00Z)
        var year2025 = await reportHandler.Handle(
            new GetLotRevenueReportQuery(
                lotId,
                new DateTime(2024, 12, 31, 17, 0, 0, DateTimeKind.Utc),
                new DateTime(2025, 12, 31, 17, 0, 0, DateTimeKind.Utc)),
            CancellationToken.None);

        year2025.TotalTransactions.Should().Be(205);
        year2025.Payments.Should().HaveCount(205);
        year2025.GrossRevenue.Should().Be(205L * 50_000L);
        year2025.TotalRefunded.Should().Be(20_000L);
        year2025.NetRevenue.Should().Be(205L * 50_000L - 20_000L);
        year2025.AvailableYears.Should().Equal(2025, 2026);
        year2025.AvailableMonths.Should().Equal("2025-06", "2026-03");
        year2025.ByMethod.Should().Contain(m => m.Method == "Vnpay" && m.Count == 0 && m.NetAmount == 0);
        year2025.ByTransactionType.Should().NotContain(t => t.TransactionType == "MonthlyRenewal");

        // All time unbounded
        var allTime = await reportHandler.Handle(new GetLotRevenueReportQuery(lotId), CancellationToken.None);
        allTime.TotalTransactions.Should().Be(206);
        allTime.Payments.Should().HaveCount(206);
        allTime.ByTransactionType.Should().Contain(t => t.TransactionType == "MonthlyRenewal" && t.Count == 1 && t.NetAmount == 1_500_000);
    }

    [Fact]
    public async Task Handle_BuildsDailyBreakdownAndByPaymentTypeWithinBoundsAndSpanLimits()
    {
        var lotId = Guid.NewGuid();
        _bookingGatewayMock
            .Setup(g => g.GetLotOrderReferenceDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _sessionGatewayMock
            .Setup(g => g.GetLotSessionDetailsAsync(lotId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        // VN UTC+7: 2026-11-10 00:00 VN = 2026-11-09 17:00 UTC .. 2026-11-13 00:00 VN = 2026-11-12 17:00 UTC (3 days: Nov 10, 11, 12)
        var fromUtc = new DateTime(2026, 11, 9, 17, 0, 0, DateTimeKind.Utc);
        var toUtc = new DateTime(2026, 11, 12, 17, 0, 0, DateTimeKind.Utc);

        var txNov10 = PaymentTransaction.Create("D1", 100_000m, "Phí gửi xe", PaymentMethod.PayOs, PaymentType.SessionFee, "S1", lotId: lotId);
        txNov10.MarkAsCompleted(null, null, null, null, null, fromUtc.AddHours(2)); // 2026-11-10 02:00 VN

        var txNov12 = PaymentTransaction.Create("D2", 50_000m, "Đặt chỗ", PaymentMethod.Wallet, PaymentType.BookingDeposit, "B1", lotId: lotId);
        txNov12.MarkAsCompleted(null, null, null, null, null, fromUtc.AddDays(2).AddHours(5)); // 2026-11-12 05:00 VN

        var txOutOfRange = PaymentTransaction.Create("OUT", 90_000m, "Ngoài kỳ", PaymentMethod.Cash, PaymentType.DebtSettlement, "S2", lotId: lotId);
        txOutOfRange.MarkAsCompleted(null, null, null, null, null, toUtc.AddMinutes(5)); // 2026-11-13 VN

        _paymentRepoMock
            .Setup(r => r.GetCompletedRevenuePaymentsForLotAsync(lotId, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([txNov10, txNov12, txOutOfRange]);
        _walletRepoMock
            .Setup(r => r.GetRefundedAmountsByReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { ["D1"] = 20_000L });
        _paymentRepoMock
            .Setup(r => r.GetRefundedAmountsByTransactionReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());

        var boundedResult = await _handler.Handle(
            new GetLotRevenueQuery(lotId, FromUtc: fromUtc, ToUtc: toUtc, RecentLimit: 25),
            CancellationToken.None);

        boundedResult.DailyBreakdown.Should().NotBeNull();
        boundedResult.DailyBreakdown.Should().HaveCount(3);
        boundedResult.DailyBreakdown![0].Should().Be(new DailyRevenueItem("2026-11-10", 80_000L, 20_000L, 1));
        boundedResult.DailyBreakdown![1].Should().Be(new DailyRevenueItem("2026-11-11", 0L, 0L, 0));
        boundedResult.DailyBreakdown![2].Should().Be(new DailyRevenueItem("2026-11-12", 50_000L, 0L, 1));

        boundedResult.ByPaymentType.Should().NotBeNull();
        boundedResult.ByPaymentType.Should().Contain(t => t.PaymentType == "HourlySession" && t.Amount == 80_000L && t.Count == 1);
        boundedResult.ByPaymentType.Should().Contain(t => t.PaymentType == "HourlyBooking" && t.Amount == 50_000L && t.Count == 1);
        boundedResult.ByPaymentType.Should().NotContain(t => t.PaymentType == "DebtSettlement");

        // Long span (> 92 days) falls back to only dates having transactions (including Nov 13) instead of padding 100+ zero days
        var longSpanResult = await _handler.Handle(
            new GetLotRevenueQuery(lotId, FromUtc: fromUtc.AddDays(-100), ToUtc: toUtc.AddDays(5)),
            CancellationToken.None);

        longSpanResult.DailyBreakdown.Should().HaveCount(3);
        longSpanResult.DailyBreakdown![0].Date.Should().Be("2026-11-10");
        longSpanResult.DailyBreakdown![1].Date.Should().Be("2026-11-12");
        longSpanResult.DailyBreakdown![2].Date.Should().Be("2026-11-13");
    }

    /// <summary>Verifies monthlyRevenue and dailyRevenue exclude timestamps at or past the Vietnam month/day end bounds.</summary>
    [Fact]
    public async Task Handle_ExcludesPaymentsAtOrAfterVnMonthAndDayEndBounds()
    {
        var lotId = Guid.NewGuid();
        _bookingGatewayMock.Setup(g => g.GetLotOrderReferenceDetailsAsync(lotId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _sessionGatewayMock.Setup(g => g.GetLotSessionDetailsAsync(lotId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _walletRepoMock.Setup(w => w.GetRefundedAmountsByReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());
        _paymentRepoMock.Setup(p => p.GetRefundedAmountsByTransactionReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());

        var vnNow = DateTime.UtcNow.AddHours(7);
        var vnDayStartUtc = new DateTime(vnNow.Year, vnNow.Month, vnNow.Day, 0, 0, 0, DateTimeKind.Utc).AddHours(-7);
        var vnDayEndUtc = vnDayStartUtc.AddDays(1);
        var vnMonthEndUtc = new DateTime(vnNow.Year, vnNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1).AddHours(-7);

        var txToday = PaymentTransaction.Create("IN-DAY", 40_000m, "Today", PaymentMethod.Wallet, PaymentType.SessionFee, "S1", lotId: lotId);
        txToday.MarkAsCompleted(null, null, null, null, null, vnDayStartUtc.AddMinutes(10));

        var txTomorrow = PaymentTransaction.Create("NEXT-DAY", 70_000m, "Next day", PaymentMethod.Wallet, PaymentType.SessionFee, "S2", lotId: lotId);
        txTomorrow.MarkAsCompleted(null, null, null, null, null, vnDayEndUtc.AddMinutes(5));

        var txNextMonth = PaymentTransaction.Create("NEXT-MONTH", 90_000m, "Next month", PaymentMethod.Wallet, PaymentType.SessionFee, "S3", lotId: lotId);
        txNextMonth.MarkAsCompleted(null, null, null, null, null, vnMonthEndUtc);

        _paymentRepoMock.Setup(r => r.GetCompletedRevenuePaymentsForLotAsync(lotId, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([txToday, txTomorrow, txNextMonth]);

        var result = await _handler.Handle(new GetLotRevenueQuery(lotId), CancellationToken.None);

        result.TotalRevenue.Should().Be(200_000L);
        result.DailyRevenue.Should().Be(40_000L);
        var expectedMonthRevenue = vnDayEndUtc < vnMonthEndUtc ? 110_000L : 40_000L;
        result.MonthlyRevenue.Should().Be(expectedMonthRevenue);
    }

    /// <summary>Verifies InMemoryLotRevenueSnapshotCache serves repeat range queries without re-invoking gateways or repositories.</summary>
    [Fact]
    public async Task Handle_UsesSnapshotCacheAcrossDistinctDateRangeQueriesWithinTtl()
    {
        var lotId = Guid.NewGuid();
        var cache = new InMemoryLotRevenueSnapshotCache(TimeSpan.FromSeconds(15));
        var cachedHandler = new GetLotRevenueHandler(
            _paymentRepoMock.Object,
            _walletRepoMock.Object,
            _bookingGatewayMock.Object,
            _sessionGatewayMock.Object,
            NullLogger<GetLotRevenueHandler>.Instance,
            cache);

        _bookingGatewayMock.Setup(g => g.GetLotOrderReferenceDetailsAsync(lotId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _sessionGatewayMock.Setup(g => g.GetLotSessionDetailsAsync(lotId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _walletRepoMock.Setup(w => w.GetRefundedAmountsByReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());
        _paymentRepoMock.Setup(p => p.GetRefundedAmountsByTransactionReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, long>());

        var txNov10 = PaymentTransaction.Create("C1", 100_000m, "Nov 10", PaymentMethod.Wallet, PaymentType.SessionFee, "S1", lotId: lotId);
        txNov10.MarkAsCompleted(null, null, null, null, null, new DateTime(2026, 11, 10, 5, 0, 0, DateTimeKind.Utc));
        var txNov15 = PaymentTransaction.Create("C2", 50_000m, "Nov 15", PaymentMethod.Cash, PaymentType.SessionFee, "S2", lotId: lotId);
        txNov15.MarkAsCompleted(null, null, null, null, null, new DateTime(2026, 11, 15, 5, 0, 0, DateTimeKind.Utc));

        _paymentRepoMock.Setup(r => r.GetCompletedRevenuePaymentsForLotAsync(lotId, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([txNov10, txNov15]);

        var first = await cachedHandler.Handle(
            new GetLotRevenueQuery(lotId, new DateTime(2026, 11, 9, 17, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 11, 17, 0, 0, DateTimeKind.Utc)),
            CancellationToken.None);
        var second = await cachedHandler.Handle(
            new GetLotRevenueQuery(lotId, new DateTime(2026, 11, 14, 17, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc)),
            CancellationToken.None);

        first.RangeRevenue.Should().Be(100_000L);
        second.RangeRevenue.Should().Be(50_000L);
        _paymentRepoMock.Verify(r => r.GetCompletedRevenuePaymentsForLotAsync(lotId, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()), Times.Once);
        _bookingGatewayMock.Verify(g => g.GetLotOrderReferenceDetailsAsync(lotId, It.IsAny<CancellationToken>()), Times.Once);
        _sessionGatewayMock.Verify(g => g.GetLotSessionDetailsAsync(lotId, It.IsAny<CancellationToken>()), Times.Once);
    }
}
