using FluentAssertions;
using Grpc.Core;
using MediatR;
using Moq;
using SmartParking.Payment.API.Grpc;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Payments.Commands.RecordSessionCashPayment;
using SmartParking.Payment.Application.Features.Payments.Commands.SettleReservationRefund;
using SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByBookingId;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentStatus;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Grpc.Payment;

namespace SmartParking.Payment.Tests.UnitTests.Grpc;

public class PaymentGrpcServiceTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly Mock<ISender> _senderMock;
    private readonly PaymentGrpcService _service;

    public PaymentGrpcServiceTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _senderMock = new Mock<ISender>();
        _service = new PaymentGrpcService(_senderMock.Object);
    }

    [Fact]
    public async Task GetPaymentByBookingId_WithEmptyBookingId_ShouldThrowRpcException()
    {
        // Arrange
        var request = new GetPaymentByBookingIdRequest { BookingId = "" };
        var context = new TestServerCallContext();

        // Act
        var act = async () => await _service.GetPaymentByBookingId(request, context);

        // Assert
        var ex = await act.Should().ThrowAsync<RpcException>();
        ex.Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task GetPaymentByBookingId_WhenNotFound_ShouldThrowRpcException()
    {
        // Arrange
        var request = new GetPaymentByBookingIdRequest { BookingId = "SESSION_123" };
        var context = new TestServerCallContext();

        _senderMock.Setup(x => x.Send(It.Is<GetPaymentByBookingIdQuery>(q => q.BookingId == "SESSION_123"), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentByBookingResult?)null);

        // Act
        var act = async () => await _service.GetPaymentByBookingId(request, context);

        // Assert
        var ex = await act.Should().ThrowAsync<RpcException>();
        ex.Which.StatusCode.Should().Be(StatusCode.NotFound);
    }

    [Fact]
    public async Task GetPaymentByBookingId_WhenFound_ShouldReturnProtoResponse()
    {
        // Arrange
        var transaction = PaymentTransaction.Create(
            "TXN_BOOKING_FOUND",
            35000m,
            "Booking deposit",
            paymentType: PaymentType.BookingDeposit,
            orderReferenceId: "SESSION_456");
        transaction.MarkAsCompleted("VNP999", "NCB", "B123", "ATM", "00", DateTime.UtcNow);

        _paymentRepoMock.Setup(x => x.GetLatestByOrderReferenceIdAndTypeAsync("SESSION_456", PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var handler = new GetPaymentByBookingIdHandler(_paymentRepoMock.Object);
        _senderMock.Setup(x => x.Send(It.IsAny<GetPaymentByBookingIdQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetPaymentByBookingIdQuery q, CancellationToken ct) => handler.Handle(q, ct));

        var request = new GetPaymentByBookingIdRequest { BookingId = "SESSION_456" };
        var context = new TestServerCallContext();

        // Act
        var response = await _service.GetPaymentByBookingId(request, context);

        // Assert
        response.Should().NotBeNull();
        response.PaymentId.Should().Be(transaction.Id.ToString());
        response.BookingId.Should().Be("SESSION_456");
        response.Status.Should().Be("Completed");
        response.Amount.Should().Be(35000.0);
    }

    [Fact]
    public async Task GetPaymentStatus_WhenFound_ShouldReturnProtoResponse()
    {
        // Arrange
        var transaction = PaymentTransaction.Create("TXN_STATUS_01", 20000m, "Test");
        _paymentRepoMock.Setup(x => x.GetByReferenceAsync("TXN_STATUS_01", It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        var handler = new GetPaymentStatusHandler(_paymentRepoMock.Object);
        _senderMock.Setup(x => x.Send(It.IsAny<GetPaymentStatusQuery>(), It.IsAny<CancellationToken>()))
            .Returns((GetPaymentStatusQuery q, CancellationToken ct) => handler.Handle(q, ct));

        var request = new GetPaymentStatusRequest { PaymentId = "TXN_STATUS_01" };
        var context = new TestServerCallContext();

        // Act
        var response = await _service.GetPaymentStatus(request, context);

        // Assert
        response.Should().NotBeNull();
        response.PaymentId.Should().Be(transaction.Id.ToString());
        response.Status.Should().Be("Pending");
    }

    [Fact]
    public async Task SettleReservationRefund_WhenValid_ShouldReturnMappedResponse()
    {
        var reservationId = Guid.NewGuid();
        _senderMock
            .Setup(x => x.Send(
                It.Is<SettleReservationRefundCommand>(c => c.ReservationId == reservationId && c.RefundPercent == 100 && c.Reason == "cancel"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReservationRefundResult(50000m, 50000m, 0m));

        var response = await _service.SettleReservationRefund(
            new SettleReservationRefundRequest
            {
                ReservationId = reservationId.ToString(),
                RefundPercent = 100,
                Reason = "cancel"
            },
            new TestServerCallContext());

        response.RefundedAmount.Should().Be(50000);
        response.WalletRefundedAmount.Should().Be(50000);
        response.CashRefundQueuedAmount.Should().Be(0);
        response.RefundChannel.Should().Be("Wallet");
    }

    [Fact]
    public async Task SettleReservationRefund_WithInvalidGuid_ShouldThrowInvalidArgument()
    {
        var act = async () => await _service.SettleReservationRefund(
            new SettleReservationRefundRequest { ReservationId = "not-a-guid", RefundPercent = 100 },
            new TestServerCallContext());

        var ex = await act.Should().ThrowAsync<RpcException>();
        ex.Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }

    [Fact]
    public async Task SettleReservationRefund_WhenBookingUnavailable_ShouldThrowUnavailable()
    {
        var reservationId = Guid.NewGuid();
        _senderMock
            .Setup(x => x.Send(It.IsAny<SettleReservationRefundCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Booking unavailable"));

        var act = async () => await _service.SettleReservationRefund(
            new SettleReservationRefundRequest { ReservationId = reservationId.ToString(), RefundPercent = 100 },
            new TestServerCallContext());

        var ex = await act.Should().ThrowAsync<RpcException>();
        ex.Which.StatusCode.Should().Be(StatusCode.Unavailable);
    }

    [Fact]
    public async Task GetLotRevenue_WhenValidLot_ShouldReturnMappedProtoResponse()
    {
        var lotId = Guid.NewGuid();
        var paidAt = DateTime.UtcNow;
        var expected = new LotRevenueResult(
            TotalRevenue: 150_000,
            MonthlyRevenue: 150_000,
            DailyRevenue: 50_000,
            RangeRevenue: 150_000,
            TotalRefunded: 10_000,
            TotalTransactions: 2,
            ByMethod: [new PaymentMethodRevenueItem("Wallet", 100_000, 1), new PaymentMethodRevenueItem("Cash", 50_000, 1)],
            Payments: [new LotPaymentRecord(Guid.NewGuid(), "TXN-1", 110_000, 10_000, "Wallet", "BookingDeposit", "RES-1", paidAt, "Dat cho", "51A-123.45", "ev", "HourlyBooking")],
            AvailableYears: [2026, 2025],
            AvailableMonths: ["2026-09", "2025-05"],
            DailyBreakdown: [new SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue.DailyRevenueItem("2026-11-20", 150_000, 10_000, 2)],
            ByPaymentType: [new PaymentTypeRevenueItem("HourlyBooking", 100_000, 1), new PaymentTypeRevenueItem("ManualHourly", 50_000, 1)]);

        _senderMock
            .Setup(x => x.Send(It.Is<GetLotRevenueQuery>(q => q.ParkingLotId == lotId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var response = await _service.GetLotRevenue(
            new GetLotRevenueRequest { ParkingLotId = lotId.ToString(), RecentLimit = 25 },
            new TestServerCallContext());

        response.TotalRevenue.Should().Be(150_000);
        response.MonthlyRevenue.Should().Be(150_000);
        response.DailyRevenue.Should().Be(50_000);
        response.TotalRefunded.Should().Be(10_000);
        response.AvailableYears.Should().Equal(2026, 2025);
        response.AvailableMonths.Should().Equal("2026-09", "2025-05");
        response.ByMethod.Should().HaveCount(2);
        response.DailyBreakdown.Should().ContainSingle(d =>
            d.Date == "2026-11-20" && d.NetRevenue == 150_000 && d.RefundedAmount == 10_000 && d.TransactionCount == 2);
        response.ByPaymentType.Should().HaveCount(2);
        response.ByPaymentType.Should().Contain(t => t.PaymentType == "HourlyBooking" && t.Amount == 100_000 && t.Count == 1);
        response.Payments.Should().ContainSingle(p =>
            p.TransactionReference == "TXN-1"
            && p.VehiclePlate == "51A-123.45"
            && p.VehicleType == "ev"
            && p.TransactionType == "HourlyBooking");
    }

    [Fact]
    public async Task GetLotRevenueReport_WhenValidLot_ShouldMapPeriodBreakdownsAndAllPayments()
    {
        var lotId = Guid.NewGuid();
        var paidAt = new DateTime(2026, 5, 10, 4, 0, 0, DateTimeKind.Utc);
        var expected = new LotRevenueReportResult(
            GrossRevenue: 1_500_000,
            TotalRefunded: 100_000,
            NetRevenue: 1_400_000,
            TotalTransactions: 2,
            AvailableYears: [2025, 2026],
            ByMethod: [new ReportMethodBreakdown("Wallet", 1_500_000, 100_000, 1_400_000, 2)],
            ByTransactionType: [new ReportTransactionTypeBreakdown("MonthlySubscription", 1_500_000, 100_000, 1_400_000, 2)],
            Payments: [new LotPaymentRecord(Guid.NewGuid(), "TXN-SUB-1", 1_500_000, 100_000, "Wallet", "MonthlySubscription", "SUB-1", paidAt, "Ve thang", "51K-999.99", "ev", "MonthlySubscription")],
            AvailableMonths: ["2025-05", "2026-05"]);

        _senderMock
            .Setup(x => x.Send(It.Is<GetLotRevenueReportQuery>(q => q.ParkingLotId == lotId), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var response = await _service.GetLotRevenueReport(
            new GetLotRevenueReportRequest { ParkingLotId = lotId.ToString() },
            new TestServerCallContext());

        response.GrossRevenue.Should().Be(1_500_000);
        response.TotalRefunded.Should().Be(100_000);
        response.NetRevenue.Should().Be(1_400_000);
        response.TotalTransactions.Should().Be(2);
        response.AvailableYears.Should().Equal(2025, 2026);
        response.AvailableMonths.Should().Equal("2025-05", "2026-05");
        response.ByMethod.Should().ContainSingle(m => m.Method == "Wallet" && m.NetAmount == 1_400_000);
        response.ByTransactionType.Should().ContainSingle(t => t.TransactionType == "MonthlySubscription" && t.Count == 2);
        response.Payments.Should().ContainSingle(p => p.TransactionReference == "TXN-SUB-1");
    }

    /// <summary>
    /// Verifies RecordSessionCashPayment delegates to MediatR and maps the persisted payment identifier.
    /// </summary>
    [Fact]
    public async Task RecordSessionCashPayment_WhenValid_ShouldReturnMappedResponse()
    {
        var sessionId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();

        _senderMock
            .Setup(x => x.Send(
                It.Is<RecordInternalSessionCashPaymentCommand>(c =>
                    c.SessionId == sessionId && c.ParkingLotId == lotId && c.Amount == 30_000m && c.LicensePlate == "51H-123.45"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecordInternalSessionCashPaymentResult(paymentId, "CASH_123", false));

        var response = await _service.RecordSessionCashPayment(
            new RecordSessionCashPaymentRequest
            {
                SessionId = sessionId.ToString(),
                ParkingLotId = lotId.ToString(),
                Amount = 30_000,
                LicensePlate = "51H-123.45"
            },
            new TestServerCallContext());

        response.PaymentId.Should().Be(paymentId.ToString());
        response.TransactionReference.Should().Be("CASH_123");
        response.AlreadyRecorded.Should().BeFalse();
    }

    /// <summary>
    /// Verifies RecordSessionCashPayment rejects invalid GUID identifiers with InvalidArgument.
    /// </summary>
    [Fact]
    public async Task RecordSessionCashPayment_WithInvalidGuid_ShouldThrowInvalidArgument()
    {
        var act = async () => await _service.RecordSessionCashPayment(
            new RecordSessionCashPaymentRequest { SessionId = "bad-guid", ParkingLotId = Guid.NewGuid().ToString(), Amount = 30_000 },
            new TestServerCallContext());

        var ex = await act.Should().ThrowAsync<RpcException>();
        ex.Which.StatusCode.Should().Be(StatusCode.InvalidArgument);
    }
}

/// <summary>
/// Minimal test implementation of ServerCallContext for Payment gRPC tests.
/// </summary>
public class TestServerCallContext : ServerCallContext
{
    private readonly Metadata _requestHeaders = new();
    private readonly CancellationToken _cancellationToken = CancellationToken.None;

    protected override string MethodCore => "TestMethod";
    protected override string HostCore => "localhost";
    protected override string PeerCore => "127.0.0.1";
    protected override DateTime DeadlineCore => DateTime.MaxValue;
    protected override Metadata RequestHeadersCore => _requestHeaders;
    protected override CancellationToken CancellationTokenCore => _cancellationToken;
    protected override Metadata ResponseTrailersCore => new();
    protected override Status StatusCore { get; set; }
    protected override WriteOptions? WriteOptionsCore { get; set; }
    protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());

    protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => null!;
    protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
}

