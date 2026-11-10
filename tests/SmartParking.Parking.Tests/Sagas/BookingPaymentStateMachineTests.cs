using FluentAssertions;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Parking.Infrastructure.Persistence.Sagas;
using SmartParking.Parking.Infrastructure.Sagas;
using SmartParking.Shared.Contracts.Events.Booking;
using Xunit;

namespace SmartParking.Parking.Tests.Sagas;

/// <summary>
/// Every payment ends in a confirmed booking or exactly one refund to the payer, whatever order events arrive in.
/// Uses the in-memory harness, so no RabbitMQ or database is needed.
/// </summary>
public sealed class BookingPaymentStateMachineTests : IAsyncLifetime
{
    private ServiceProvider _provider = null!;
    private ITestHarness _harness = null!;
    private ISagaStateMachineTestHarness<BookingPaymentStateMachine, BookingPaymentState> _saga = null!;
    private BookingPaymentStateMachine _machine = null!;

    private readonly Guid _reservationId = Guid.NewGuid();
    private readonly Guid _ownerId = Guid.NewGuid();
    private readonly Guid _payerId = Guid.NewGuid();
    private readonly Guid _paymentId = Guid.NewGuid();
    private const decimal Price = 50_000m;

    public async Task InitializeAsync()
    {
        _provider = new ServiceCollection()
            .AddLogging()
            .AddMassTransitTestHarness(x =>
            {
                x.AddSagaStateMachine<BookingPaymentStateMachine, BookingPaymentState>().InMemoryRepository();
            })
            .BuildServiceProvider(true);
        _harness = _provider.GetRequiredService<ITestHarness>();
        _harness.TestTimeout = TimeSpan.FromSeconds(15);
        _harness.TestInactivityTimeout = TimeSpan.FromSeconds(1);
        await _harness.Start();
        _saga = _harness.GetSagaStateMachineHarness<BookingPaymentStateMachine, BookingPaymentState>();
        _machine = _saga.StateMachine;
    }

    public async Task DisposeAsync()
    {
        await _harness.Stop();
        await _provider.DisposeAsync();
    }

    private ReservationCreatedEvent Created() => new(_reservationId, _ownerId, Price, DateTime.UtcNow.AddMinutes(15));
    private BookingPaymentSucceededEvent Paid(Guid? paymentId = null, decimal amount = Price) =>
        new(_reservationId, paymentId ?? _paymentId, _payerId, amount, "Wallet", DateTime.UtcNow);
    private ReservationConfirmedEvent Confirmed() => new(_reservationId, _ownerId);

    // Waits for this exact message to be consumed, so assertions never race the saga.
    private async Task Send<T>(T message) where T : class
    {
        var messageId = NewId.NextGuid();
        await _harness.Bus.Publish(message, message.GetType(), c => c.MessageId = messageId);
        (await _harness.Consumed.Any(x => x.Context!.MessageId == messageId)).Should().BeTrue("the saga should consume the message");
    }

    private async Task<BookingPaymentState> Instance(State expected)
    {
        var id = await _saga.Exists(_reservationId, x => expected);
        id.Should().NotBeNull($"the saga should be in {expected.Name}");
        return _saga.Sagas.Contains(_reservationId);
    }

    private int Published<T>() where T : class => _harness.Published.Select<T>().Count();

    private List<BookingRefundRequested> Refunds() =>
        _harness.Published.Select<BookingRefundRequested>().Select(m => m.Context!.Message).ToList();

    [Fact]
    public async Task Created_WaitsForPayment()
    {
        await Send(Created());

        var saga = await Instance(_machine.AwaitingPayment);
        saga.OwnerUserId.Should().Be(_ownerId);
        saga.TotalAmount.Should().Be(Price);
    }

    [Fact]
    public async Task Paid_AsksParkingToConfirm_ThenConfirmed()
    {
        await Send(Created());
        await Send(Paid());

        var saga = await Instance(_machine.Confirming);
        saga.PaymentId.Should().Be(_paymentId);
        saga.PayerUserId.Should().Be(_payerId);

        await Send(Confirmed());
        await Instance(_machine.Confirmed);
        // Published.Select waits for the harness to go idle, so it is read only after the last message.
        _harness.Published.Select<ConfirmPaidReservation>()
            .Should().ContainSingle(m => m.Context!.Message.PaymentId == _paymentId && m.Context!.Message.Amount == Price);
        Refunds().Should().BeEmpty();
    }

    [Fact]
    public async Task PaymentBeforeCreated_StillConfirms_AndCreatedOnlyFillsTheGaps()
    {
        await Send(Paid());
        await Instance(_machine.Confirming);

        await Send(Created());

        var saga = await Instance(_machine.Confirming);
        saga.OwnerUserId.Should().Be(_ownerId);
        saga.PaymentId.Should().Be(_paymentId);
    }

    [Fact]
    public async Task WalletConfirmedBeforePaymentEvent_TakesThePaymentAsTheBookingPayment_NoRefund()
    {
        await Send(Created());
        await Send(Confirmed());
        await Instance(_machine.Confirmed);

        await Send(Paid());

        var saga = await Instance(_machine.Confirmed);
        saga.PaymentId.Should().Be(_paymentId);
        Refunds().Should().BeEmpty();
        Published<ConfirmPaidReservation>().Should().Be(0);
    }

    [Fact]
    public async Task ConfirmedFirst_ThenASecondPayment_RefundsOnlyTheSecond()
    {
        await Send(Confirmed());
        await Send(Paid());
        var second = Guid.NewGuid();

        await Send(Paid(second));

        Refunds().Should().ContainSingle().Which.Should().Be(
            new BookingRefundRequested(_reservationId, second, _payerId, Price, "DUPLICATE_PAYMENT"));
    }

    [Fact]
    public async Task SamePaymentTwice_IsNotRefunded()
    {
        await Send(Created());
        await Send(Paid());
        await Send(Paid());
        await Send(Confirmed());
        await Send(Paid());

        await Instance(_machine.Confirmed);
        Refunds().Should().BeEmpty();
        Published<ConfirmPaidReservation>().Should().Be(1);
    }

    [Fact]
    public async Task SecondPaymentWhileConfirming_IsRefunded_FirstStillConfirms()
    {
        await Send(Created());
        await Send(Paid());
        var second = Guid.NewGuid();

        await Send(Paid(second));
        await Send(Confirmed());

        await Instance(_machine.Confirmed);
        Refunds().Should().ContainSingle(r => r.PaymentId == second);
    }

    [Fact]
    public async Task Rejected_RefundsThePrimaryPaymentToThePayer()
    {
        await Send(Created());
        await Send(Paid());

        await Send(new ReservationPaymentRejectedEvent(_reservationId, _paymentId, "SLOT_UNAVAILABLE"));

        await Instance(_machine.RefundPending);

        await Send(new BookingRefundedEvent(_reservationId, _paymentId, _payerId, Price, DateTime.UtcNow));
        await Instance(_machine.Refunded);
        Refunds().Should().ContainSingle().Which.Should().Be(
            new BookingRefundRequested(_reservationId, _paymentId, _payerId, Price, "SLOT_UNAVAILABLE"));
    }

    [Fact]
    public async Task RejectionOfAnotherPayment_DoesNotRefundThePrimary()
    {
        await Send(Created());
        await Send(Paid());

        await Send(new ReservationPaymentRejectedEvent(_reservationId, Guid.NewGuid(), "SLOT_UNAVAILABLE"));

        await Instance(_machine.Confirming);
        Refunds().Should().BeEmpty();
    }

    [Fact]
    public async Task PaymentArrivingAfterTheRefund_IsRefundedToo()
    {
        await Send(Created());
        await Send(Paid());
        await Send(new ReservationPaymentRejectedEvent(_reservationId, _paymentId, "SLOT_UNAVAILABLE"));
        await Send(new BookingRefundedEvent(_reservationId, _paymentId, _payerId, Price, DateTime.UtcNow));
        await Instance(_machine.Refunded);
        var late = Guid.NewGuid();

        await Send(Paid(late));

        await Instance(_machine.Refunded);
        Refunds().Select(r => r.PaymentId).Should().BeEquivalentTo(new[] { _paymentId, late });
    }

    [Fact]
    public async Task ConfirmFault_RefundsThePrimaryPayment()
    {
        await Send(Created());
        await Send(Paid());
        var command = new ConfirmPaidReservation(_reservationId, _paymentId, Price);

        var messageId = NewId.NextGuid();
        await _harness.Bus.Publish<Fault<ConfirmPaidReservation>>(new
        {
            Message = command,
            FaultId = Guid.NewGuid(),
            Timestamp = DateTime.UtcNow,
            Exceptions = Array.Empty<ExceptionInfo>(),
            FaultMessageTypes = new[] { "urn:message:SmartParking.Shared.Contracts.Events.Booking:ConfirmPaidReservation" }
        }, c => c.MessageId = messageId);
        (await _harness.Consumed.Any(x => x.Context!.MessageId == messageId)).Should().BeTrue();

        await Instance(_machine.RefundPending);
        Refunds().Should().ContainSingle(r => r.PaymentId == _paymentId && r.Reason == "CONFIRM_FAILED");
    }

    [Fact]
    public async Task ExpiredThenPaid_AsksParkingToConfirmLate()
    {
        await Send(Created());
        await Send(new ReservationExpiredEvent(_reservationId, _ownerId));
        await Instance(_machine.Expired);

        await Send(Paid());

        await Instance(_machine.Confirming);
        Published<ConfirmPaidReservation>().Should().Be(1);
    }

    [Fact]
    public async Task CancelledThenPaid_AsksParkingToConfirm_WhichRejects_ThenRefunds()
    {
        await Send(Created());
        await Send(new ReservationCancelledEvent(_reservationId, _ownerId));
        await Instance(_machine.Cancelled);

        await Send(Paid());
        await Instance(_machine.Confirming);
        await Send(new ReservationPaymentRejectedEvent(_reservationId, _paymentId, "RESERVATION_NOT_PAYABLE"));

        await Instance(_machine.RefundPending);
        Refunds().Should().ContainSingle(r => r.PaymentId == _paymentId);
    }

    [Fact]
    public async Task ExpiryWhileConfirming_IsIgnored_ParkingDecides()
    {
        await Send(Created());
        await Send(Paid());

        await Send(new ReservationExpiredEvent(_reservationId, _ownerId));

        await Instance(_machine.Confirming);
    }

    [Fact]
    public async Task RefundOfASecondPayment_DoesNotCloseTheSaga()
    {
        await Send(Created());
        await Send(Paid());
        await Send(new ReservationPaymentRejectedEvent(_reservationId, _paymentId, "SLOT_UNAVAILABLE"));
        var second = Guid.NewGuid();
        await Send(Paid(second));

        await Send(new BookingRefundedEvent(_reservationId, second, _payerId, Price, DateTime.UtcNow));

        await Instance(_machine.RefundPending);
        Refunds().Select(r => r.PaymentId).Should().BeEquivalentTo(new[] { _paymentId, second });
    }

    [Fact]
    public async Task RepeatedEventsInFinalStates_AreIgnored_WithoutFaults()
    {
        await Send(Created());
        await Send(Paid());
        await Send(Confirmed());

        await Send(Confirmed());
        await Send(new ReservationPaymentRejectedEvent(_reservationId, _paymentId, "X"));
        await Send(new ReservationExpiredEvent(_reservationId, _ownerId));
        await Send(new BookingRefundedEvent(_reservationId, _paymentId, _payerId, Price, DateTime.UtcNow));

        await Instance(_machine.Confirmed);
        Refunds().Should().BeEmpty();
        _harness.Published.Select<Fault>().Should().BeEmpty();
    }

    [Theory]
    [InlineData("cancelled")]
    [InlineData("expired")]
    [InlineData("rejected")]
    [InlineData("refunded")]
    public async Task EventsThatCannotStartASaga_AreDropped(string kind)
    {
        object message = kind switch
        {
            "cancelled" => new ReservationCancelledEvent(_reservationId, _ownerId),
            "expired" => new ReservationExpiredEvent(_reservationId, _ownerId),
            "rejected" => new ReservationPaymentRejectedEvent(_reservationId, _paymentId, "X"),
            _ => new BookingRefundedEvent(_reservationId, _paymentId, _payerId, Price, DateTime.UtcNow)
        };

        await Send(message);

        _saga.Sagas.Contains(_reservationId).Should().BeNull();
        _harness.Published.Select<Fault>().Should().BeEmpty();
    }
}
