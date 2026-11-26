using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.Payments.Queries.GetLotRevenue;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class LotRevenueEdgeCaseTests
{
    private readonly Mock<IPaymentRepository> _payments = new();
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<IBookingServiceGateway> _booking = new();
    private readonly Mock<ISessionGateway> _sessions = new();

    /// <summary>Configures empty external references and refund dictionaries.</summary>
    public LotRevenueEdgeCaseTests()
    {
        _booking.Setup(b => b.GetLotOrderReferenceDetailsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<BookingOrderReferenceMetadata>());
        _booking.Setup(b => b.GetLotOrderReferencesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<string>());
        _sessions.Setup(s => s.GetLotSessionDetailsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<SessionReferenceMetadata>());
        _sessions.Setup(s => s.GetLotSessionIdsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<string>());
        _wallets.Setup(w => w.GetRefundedAmountsByReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, long>());
        _payments.Setup(p => p.GetRefundedAmountsByTransactionReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, long>());
    }

    /// <summary>Creates the revenue handler.</summary>
    /// <returns>The handler.</returns>
    private GetLotRevenueHandler Handler() => new(_payments.Object, _wallets.Object, _booking.Object, _sessions.Object, NullLogger<GetLotRevenueHandler>.Instance);

    /// <summary>Checks description fallbacks classify transaction type and vehicle without upstream data.</summary>
    /// <param name="type">Payment type.</param>
    /// <param name="method">Payment method.</param>
    /// <param name="info">The description.</param>
    /// <param name="vehicle">Expected vehicle type.</param>
    /// <param name="classification">Expected transaction classification.</param>
    /// <returns>The query assertion task.</returns>
    [Theory]
    [InlineData(PaymentType.MonthlySubscription, PaymentMethod.Wallet, "gia hạn (ev) 51A-12345", "ev", "MonthlyRenewal")]
    [InlineData(PaymentType.MonthlySubscription, PaymentMethod.Wallet, "hybrid", "hybrid", "MonthlySubscription")]
    [InlineData(PaymentType.BookingDeposit, PaymentMethod.Vnpay, "vé tháng xe xăng", "gas/oil", "MonthlyBooking")]
    [InlineData(PaymentType.BookingDeposit, PaymentMethod.Vnpay, "suv", "suv", "HourlyBooking")]
    [InlineData(PaymentType.DebtSettlement, PaymentMethod.Cash, "sedan", "sedan", "DebtSettlement")]
    [InlineData(PaymentType.SessionFee, PaymentMethod.Wallet, "qua đêm xe máy", "motorbike", "OvernightSession")]
    [InlineData(PaymentType.SessionFee, PaymentMethod.Cash, "ô tô", "Car", "ManualHourly")]
    [InlineData(PaymentType.SessionFee, PaymentMethod.Wallet, "51A-12345", "Car", "HourlySession")]
    [InlineData(PaymentType.SessionFee, PaymentMethod.Wallet, "manual", "", "HourlySession")]
    [InlineData(PaymentType.SessionFee, PaymentMethod.Wallet, "tại cổng", "", "ManualHourly")]
    public async Task Handle_NoMetadata_InfersDescriptionClassification(PaymentType type, PaymentMethod method, string info, string vehicle, string classification)
    {
        var payment = PaymentTransaction.Create("TX", 100, info, method, type);
        _payments.Setup(p => p.GetCompletedRevenuePaymentsForLotAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { payment });
        var result = await Handler().Handle(new(Guid.NewGuid()), default);
        result.TotalRevenue.Should().Be(100); result.TotalTransactions.Should().Be(1);
        var row = result.Payments.Should().ContainSingle().Subject;
        row.TransactionType.Should().Be(classification); row.VehicleType.Should().Be(vehicle);
        result.ByMethod.Should().Contain(m => m.Method == method.ToString() && m.Amount == 100 && m.Count == 1);
    }

    /// <summary>Checks combined refund amounts are capped at gross and the range upper bound is exclusive.</summary>
    /// <returns>The query assertion task.</returns>
    [Fact]
    public async Task Handle_RefundsAndRangeBoundary_ClampsNetAndUsesExclusiveEnd()
    {
        var now = DateTime.UtcNow; var lot = Guid.NewGuid();
        var first = PaymentTransaction.Create("A", 100.5m, "Parking", PaymentMethod.Wallet);
        var second = PaymentTransaction.Create("B", 50, "Parking", PaymentMethod.Cash);
        first.MarkAsCompleted("A", null, null, null, "00", now.AddMinutes(-1)); second.MarkAsCompleted("B", null, null, null, "00", now);
        _payments.Setup(p => p.GetCompletedRevenuePaymentsForLotAsync(lot, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { first, second });
        _wallets.Setup(w => w.GetRefundedAmountsByReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, long> { ["A"] = 80 });
        _payments.Setup(p => p.GetRefundedAmountsByTransactionReferencesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, long> { ["A"] = 40, ["B"] = -10 });
        var result = await Handler().Handle(new(lot, now.AddHours(-1), now, 1), default);
        result.TotalRevenue.Should().Be(50); result.TotalRefunded.Should().Be(101); result.RangeRevenue.Should().Be(0);
        result.Payments.Should().ContainSingle().Which.Id.Should().Be(second.Id);
    }

    /// <summary>Checks external outages still permit directly attributed revenue while cancellation propagates.</summary>
    /// <param name="cancelled">Whether the upstream call was cancelled.</param>
    /// <returns>The query assertion task.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Handle_UpstreamFailure_IsolatesOutageButPropagatesCancellation(bool cancelled)
    {
        Exception error = cancelled ? new OperationCanceledException() : new IOException("down");
        _booking.Setup(b => b.GetLotOrderReferenceDetailsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ThrowsAsync(error);
        _sessions.Setup(s => s.GetLotSessionDetailsAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ThrowsAsync(error);
        _payments.Setup(p => p.GetCompletedRevenuePaymentsForLotAsync(It.IsAny<Guid>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<PaymentTransaction>());
        if (cancelled) await Handler().Invoking(h => h.Handle(new(Guid.NewGuid()), default)).Should().ThrowAsync<OperationCanceledException>();
        else { var result = await Handler().Handle(new(Guid.NewGuid(), ExtraReferenceIds: ["", "ref", "REF"]), default); result.TotalRevenue.Should().Be(0); result.ByMethod.Should().HaveCount(4); result.Payments.Should().BeEmpty(); }
    }
}
