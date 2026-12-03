using FluentAssertions;
using Moq;
using SmartParking.Booking.Application.Features.Reservations.Common;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;

namespace SmartParking.Booking.Tests.Application;

/// <summary>Unit tests for <see cref="UnpaidExtensionSettler"/> (abandoned pay-now extensions).</summary>
public class UnpaidExtensionSettlerTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 10, 4, 30, 0, DateTimeKind.Utc);
    private readonly Mock<IReservationExtensionRepository> _extensions = new();
    private readonly Mock<IPaymentStatusClient> _payments = new();

    private ReservationExtension ArrangeAwaiting(long amount = 25_000)
    {
        var ext = ReservationExtension.Create(Guid.NewGuid(), Guid.NewGuid(), NowUtc.AddMinutes(30), NowUtc.AddHours(2), amount, payNow: true, nowUtc: NowUtc);
        _extensions.Setup(r => r.GetAwaitingPaymentAsync(ext.ReservationId, It.IsAny<CancellationToken>())).ReturnsAsync([ext]);
        _extensions.Setup(r => r.TrySwitchToPayAtExitAsync(ext.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _extensions.Setup(r => r.TryMarkPaidAsync(ext.Id, It.IsAny<Guid?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        return ext;
    }

    [Fact]
    public async Task Settle_NoPaymentFound_SwitchesToPayAtExit()
    {
        var ext = ArrangeAwaiting();
        _payments.Setup(p => p.GetPaymentEvidenceAsync(ext.Id, "BookingExtension", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentStatusInfo?)null);

        var changed = await UnpaidExtensionSettler.SettleAsync(_extensions.Object, _payments.Object, ext.ReservationId, NowUtc, CancellationToken.None);

        changed.Should().Be(1);
        _extensions.Verify(r => r.TrySwitchToPayAtExitAsync(ext.Id, It.IsAny<CancellationToken>()), Times.Once);
        _extensions.Verify(r => r.TryMarkPaidAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Settle_CompletedPaymentWithLostConfirm_MarksPaid()
    {
        var ext = ArrangeAwaiting();
        var paymentId = Guid.NewGuid();
        _payments.Setup(p => p.GetPaymentEvidenceAsync(ext.Id, "BookingExtension", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 25_000, NowUtc, paymentId, "BookingExtension"));

        await UnpaidExtensionSettler.SettleAsync(_extensions.Object, _payments.Object, ext.ReservationId, NowUtc, CancellationToken.None);

        _extensions.Verify(r => r.TryMarkPaidAsync(ext.Id, paymentId, NowUtc, It.IsAny<CancellationToken>()), Times.Once);
        _extensions.Verify(r => r.TrySwitchToPayAtExitAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Settle_AmountMismatch_DoesNotMarkPaid()
    {
        var ext = ArrangeAwaiting();
        _payments.Setup(p => p.GetPaymentEvidenceAsync(ext.Id, "BookingExtension", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 1_000, NowUtc, Guid.NewGuid(), "BookingExtension"));

        await UnpaidExtensionSettler.SettleAsync(_extensions.Object, _payments.Object, ext.ReservationId, NowUtc, CancellationToken.None);

        _extensions.Verify(r => r.TrySwitchToPayAtExitAsync(ext.Id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Settle_PaymentUnreachable_Throws_ButTrySettleSwallows()
    {
        var ext = ArrangeAwaiting();
        _payments.Setup(p => p.GetPaymentEvidenceAsync(ext.Id, "BookingExtension", null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("payment down"));

        var settle = () => UnpaidExtensionSettler.SettleAsync(_extensions.Object, _payments.Object, ext.ReservationId, NowUtc, CancellationToken.None);
        await settle.Should().ThrowAsync<InvalidOperationException>();

        var trySettle = () => UnpaidExtensionSettler.TrySettleAsync(_extensions.Object, _payments.Object, ext.ReservationId, NowUtc, null, CancellationToken.None);
        await trySettle.Should().NotThrowAsync();
        _extensions.Verify(r => r.TrySwitchToPayAtExitAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}

