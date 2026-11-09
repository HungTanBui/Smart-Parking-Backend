using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Persistence.Repositories;
using Xunit;

namespace SmartParking.Payment.Tests.UnitTests.Persistence;

public class BookingPaymentEventsTests
{
    private static readonly Guid ReservationId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    private static PaymentTransaction Booking(PaymentType type = PaymentType.BookingDeposit, string? orderRef = null, bool completed = true)
    {
        var tx = PaymentTransaction.Create(
            transactionReference: "REF_1",
            amount: 30_000m,
            orderInfo: "Dat cho",
            paymentMethod: PaymentMethod.Wallet,
            paymentType: type,
            orderReferenceId: orderRef ?? ReservationId.ToString(),
            userId: UserId);
        if (completed)
        {
            tx.MarkAsCompleted("REF_1", "WALLET", "REF_1", "INTERNAL_WALLET", "00", DateTime.UtcNow);
        }
        return tx;
    }

    [Fact]
    public void Booking_payment_moved_to_success_publishes_event()
    {
        var tx = Booking();

        var evt = BookingPaymentEvents.TryCreate(tx, EntityState.Modified, PaymentStatus.Pending);

        evt.Should().NotBeNull();
        evt!.ReservationId.Should().Be(ReservationId);
        evt.PaymentId.Should().Be(tx.Id);
        evt.UserId.Should().Be(UserId);
        evt.Amount.Should().Be(30_000m);
    }

    [Fact]
    public void Booking_payment_added_already_completed_publishes_event()
    {
        BookingPaymentEvents.TryCreate(Booking(), EntityState.Added, null).Should().NotBeNull();
    }

    [Fact]
    public void Already_successful_payment_saved_again_publishes_nothing()
    {
        BookingPaymentEvents.TryCreate(Booking(), EntityState.Modified, PaymentStatus.Success).Should().BeNull();
    }

    [Theory]
    [InlineData(PaymentType.WalletTopup)]
    [InlineData(PaymentType.DebtSettlement)]
    public void Non_booking_payment_publishes_nothing(PaymentType type)
    {
        BookingPaymentEvents.TryCreate(Booking(type), EntityState.Added, null).Should().BeNull();
    }

    [Fact]
    public void Pending_or_unparseable_reference_publishes_nothing()
    {
        BookingPaymentEvents.TryCreate(Booking(completed: false), EntityState.Added, null).Should().BeNull();
        BookingPaymentEvents.TryCreate(Booking(orderRef: "RES-20261109-123456"), EntityState.Added, null).Should().BeNull();
    }
}
