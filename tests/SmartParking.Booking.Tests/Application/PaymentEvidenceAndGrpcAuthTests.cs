using FluentAssertions;
using Grpc.Core;
using MassTransit;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Booking.API.Grpc;
using SmartParking.Booking.Application.Common.Exceptions;
using SmartParking.Booking.Application.Features.Reservations.Commands.ConfirmReservation;
using SmartParking.Booking.Application.Features.Subscriptions.Commands.ConfirmSubscriptionOrder;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Booking.Domain.Entities;
using SmartParking.Booking.Domain.Enums;
using SmartParking.Booking.Domain.Interfaces;
using SmartParking.Booking.Infrastructure.Consumers;
using SmartParking.Shared.Contracts.Events.Payment;
using SmartParking.Shared.Grpc.Security;

namespace SmartParking.Booking.Tests.Application;

public class PaymentEvidenceAndGrpcAuthTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid LotId = Guid.NewGuid();
    private static readonly Guid SlotId = Guid.NewGuid();

    [Fact]
    public async Task InternalPortInterceptor_ShouldEnforceCallerAllowlistAndSecret_OnMutatingRpcs()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Kestrel:Endpoints:gRpc:Url"] = "http://0.0.0.0:5108",
                ["InternalGrpc:SharedSecret"] = "super-secret-internal-key",
                ["InternalGrpc:RequireAuth"] = "true"
            })
            .Build();

        var interceptor = new InternalPortInterceptor(config);

        ServerCallContext MakeCtx(string method, Metadata? headers = null)
        {
            var http = new DefaultHttpContext();
            http.Connection.LocalPort = 5108;
            return new AuthTestServerCallContext(http, method, headers ?? new Metadata());
        }

        // 1. Missing headers on ConfirmBooking -> PermissionDenied
        await FluentActions.Invoking(() =>
                interceptor.UnaryServerHandler("req", MakeCtx("/booking.BookingGrpc/ConfirmBooking"), (_, _) => Task.FromResult("ok")))
            .Should().ThrowAsync<RpcException>()
            .Where(e => e.StatusCode == StatusCode.PermissionDenied);

        // 2. Wrong shared secret -> PermissionDenied
        var wrongKeyHeaders = new Metadata
        {
            { InternalGrpcAuthHelper.ServiceNameHeader, "Payment" },
            { InternalGrpcAuthHelper.ServiceKeyHeader, "wrong-key" }
        };
        await FluentActions.Invoking(() =>
                interceptor.UnaryServerHandler("req", MakeCtx("/booking.BookingGrpc/ConfirmBooking", wrongKeyHeaders), (_, _) => Task.FromResult("ok")))
            .Should().ThrowAsync<RpcException>()
            .Where(e => e.StatusCode == StatusCode.PermissionDenied);

        // 3. Valid secret but unauthorized caller service (Session calling ConfirmBooking) -> PermissionDenied
        var unauthorizedCallerHeaders = new Metadata
        {
            { InternalGrpcAuthHelper.ServiceNameHeader, "Session" },
            { InternalGrpcAuthHelper.ServiceKeyHeader, "super-secret-internal-key" }
        };
        await FluentActions.Invoking(() =>
                interceptor.UnaryServerHandler("req", MakeCtx("/booking.BookingGrpc/ConfirmBooking", unauthorizedCallerHeaders), (_, _) => Task.FromResult("ok")))
            .Should().ThrowAsync<RpcException>()
            .Where(e => e.StatusCode == StatusCode.PermissionDenied);

        // 4. Valid Payment caller on ConfirmBooking -> Allowed
        var paymentCallerHeaders = new Metadata
        {
            { InternalGrpcAuthHelper.ServiceNameHeader, "Payment" },
            { InternalGrpcAuthHelper.ServiceKeyHeader, "super-secret-internal-key" }
        };
        var confirmResult = await interceptor.UnaryServerHandler(
            "req", MakeCtx("/booking.BookingGrpc/ConfirmBooking", paymentCallerHeaders), (_, _) => Task.FromResult("confirmed"));
        confirmResult.Should().Be("confirmed");

        // 5. Valid Session caller on CompleteReservation -> Allowed
        var sessionCallerHeaders = new Metadata
        {
            { InternalGrpcAuthHelper.ServiceNameHeader, "Session" },
            { InternalGrpcAuthHelper.ServiceKeyHeader, "super-secret-internal-key" }
        };
        var completeResult = await interceptor.UnaryServerHandler(
            "req", MakeCtx("/booking.BookingGrpc/CompleteReservation", sessionCallerHeaders), (_, _) => Task.FromResult("completed"));
        completeResult.Should().Be("completed");

        // 6. Read-only RPC without internal caller headers -> Allowed on gRPC port
        var readResult = await interceptor.UnaryServerHandler(
            "req", MakeCtx("/booking.BookingGrpc/GetBookingById"), (_, _) => Task.FromResult("read-ok"));
        readResult.Should().Be("read-ok");
    }

    [Fact]
    public async Task ConfirmReservation_WithValidEvidence_ShouldConfirmPersistTxId_AndRetryIdempotently()
    {
        var paymentId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            LotId, Guid.NewGuid(), Guid.NewGuid(), SlotId, "A-01",
            UserId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        var repoMock = new Mock<IReservationRepository>();
        repoMock.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);

        var parkingMock = new Mock<IParkingSlotGateway>();
        var uowMock = new Mock<IUnitOfWork>();
        var notifMock = new Mock<INotificationSender>();
        var paymentsMock = new Mock<IPaymentStatusClient>();
        paymentsMock
            .Setup(p => p.GetPaymentEvidenceAsync(reservation.Id, "BookingDeposit", paymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 50_000, DateTime.UtcNow, paymentId, "BookingDeposit"));

        var handler = new ConfirmReservationCommandHandler(
            repoMock.Object, parkingMock.Object, uowMock.Object, notifMock.Object, paymentsMock.Object);

        // First call confirms and records ConfirmedPaymentTransactionId
        var first = await handler.Handle(
            new ConfirmReservationCommand(reservation.Id, 50_000m, paymentId, "BookingDeposit"),
            CancellationToken.None);

        first.Status.Should().Be("Confirmed");
        reservation.ConfirmedPaymentTransactionId.Should().Be(paymentId);

        // Retrying with the exact same PaymentTransactionId returns idempotent success without re-holding or notifying
        var retry = await handler.Handle(
            new ConfirmReservationCommand(reservation.Id, 50_000m, paymentId, "BookingDeposit"),
            CancellationToken.None);

        retry.Status.Should().Be("Confirmed");
        parkingMock.Verify(g => g.HoldSlotAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        notifMock.Verify(n => n.SendAsync(It.IsAny<NotificationMessage>(), It.IsAny<CancellationToken>()), Times.Once);

        // Retrying with a different PaymentTransactionId is rejected
        var otherPaymentId = Guid.NewGuid();
        var otherAct = () => handler.Handle(
            new ConfirmReservationCommand(reservation.Id, 50_000m, otherPaymentId, "BookingDeposit"),
            CancellationToken.None);
        await otherAct.Should().ThrowAsync<BusinessRuleException>();
    }

    [Theory]
    [InlineData("Pending", 50_000, "BookingDeposit")]
    [InlineData("Completed", 40_000, "BookingDeposit")]
    [InlineData("Completed", 50_000, "WalletTopup")]
    public async Task ConfirmReservation_WhenPaymentEvidenceInvalid_ShouldRejectAndKeepPending(
        string status, long amount, string paymentType)
    {
        var paymentId = Guid.NewGuid();
        var reservation = Reservation.CreatePending(
            LotId, Guid.NewGuid(), Guid.NewGuid(), SlotId, "A-01",
            UserId, "51A-12345", "car4",
            DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddHours(2), 50_000);

        var repoMock = new Mock<IReservationRepository>();
        repoMock.Setup(r => r.GetByIdAsync(reservation.Id, It.IsAny<CancellationToken>())).ReturnsAsync(reservation);

        var paymentsMock = new Mock<IPaymentStatusClient>();
        paymentsMock
            .Setup(p => p.GetPaymentEvidenceAsync(reservation.Id, "BookingDeposit", paymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo(status, amount, DateTime.UtcNow, paymentId, paymentType));

        var handler = new ConfirmReservationCommandHandler(
            repoMock.Object, Mock.Of<IParkingSlotGateway>(), Mock.Of<IUnitOfWork>(), Mock.Of<INotificationSender>(), paymentsMock.Object);

        var act = () => handler.Handle(
            new ConfirmReservationCommand(reservation.Id, 50_000m, paymentId, "BookingDeposit"),
            CancellationToken.None);

        await act.Should().ThrowAsync<BusinessRuleException>();
        reservation.Status.Should().Be(ReservationStatus.Pending);
        reservation.ConfirmedPaymentTransactionId.Should().BeNull();
    }

    [Fact]
    public async Task ConfirmSubscriptionOrder_PublicRestCall_ShouldRequireVerifiedPaymentEvidence()
    {
        var now = DateTime.UtcNow;
        var (sub, order) = MonthlySubscription.CreatePending(
            UserId, LotId, "Central Lot", SubscriptionPlanType.Random,
            null, null, null, null, "51A-88888", "car4",
            now, 1, 1_600_000);

        var subRepoMock = new Mock<IMonthlySubscriptionRepository>();
        subRepoMock.Setup(r => r.GetOrderByIdAsync(order.Id, It.IsAny<CancellationToken>())).ReturnsAsync(order);

        // 1. Public REST call without payment client -> rejected
        var handlerNoClient = new ConfirmSubscriptionOrderCommandHandler(
            subRepoMock.Object, Mock.Of<IParkingSlotGateway>(), Mock.Of<IUnitOfWork>(),
            NullLogger<ConfirmSubscriptionOrderCommandHandler>.Instance);

        await FluentActions.Invoking(() =>
                handlerNoClient.Handle(new ConfirmSubscriptionOrderCommand(order.Id, UserId: UserId), CancellationToken.None))
            .Should().ThrowAsync<BusinessRuleException>();
        order.Status.Should().Be(SubscriptionOrderStatus.Pending);
        sub.Status.Should().Be(SubscriptionStatus.Pending);

        // 2. Payment Service reports Pending -> rejected
        var paymentsMock = new Mock<IPaymentStatusClient>();
        paymentsMock
            .Setup(p => p.GetPaymentEvidenceAsync(order.Id, "MonthlySubscription", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Pending", 1_600_000, null, Guid.NewGuid(), "MonthlySubscription"));

        var handlerWithClient = new ConfirmSubscriptionOrderCommandHandler(
            subRepoMock.Object, Mock.Of<IParkingSlotGateway>(), Mock.Of<IUnitOfWork>(),
            NullLogger<ConfirmSubscriptionOrderCommandHandler>.Instance, paymentsMock.Object);

        await FluentActions.Invoking(() =>
                handlerWithClient.Handle(new ConfirmSubscriptionOrderCommand(order.Id, UserId: UserId), CancellationToken.None))
            .Should().ThrowAsync<BusinessRuleException>();
        order.Status.Should().Be(SubscriptionOrderStatus.Pending);

        // 3. Payment Service confirms completed MonthlySubscription -> activates subscription
        var txId = Guid.NewGuid();
        paymentsMock
            .Setup(p => p.GetPaymentEvidenceAsync(order.Id, "MonthlySubscription", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentStatusInfo("Completed", 1_600_000, now, txId, "MonthlySubscription"));

        var activated = await handlerWithClient.Handle(
            new ConfirmSubscriptionOrderCommand(order.Id, UserId: UserId),
            CancellationToken.None);

        activated.Status.Should().Be("Active");
        order.Status.Should().Be(SubscriptionOrderStatus.Paid);
        order.PaymentTransactionId.Should().Be(txId);

        // 4. Retrying with same txId is idempotent
        var retry = await handlerWithClient.Handle(
            new ConfirmSubscriptionOrderCommand(order.Id, PaymentTransactionId: txId, UserId: UserId),
            CancellationToken.None);
        retry.Status.Should().Be("Active");
    }

    [Fact]
    public async Task PaymentSucceededConsumer_ShouldDispatchMonthlySubscription_AndIgnoreWalletTopup()
    {
        var senderMock = new Mock<ISender>();
        var consumer = new PaymentSucceededReservationConsumer(
            senderMock.Object,
            NullLogger<PaymentSucceededReservationConsumer>.Instance,
            Mock.Of<IBookingEventPublisher>());

        var orderId = Guid.NewGuid();
        var subPaymentId = Guid.NewGuid();
        var subCtx = new Mock<ConsumeContext<PaymentSucceededEvent>>();
        subCtx.SetupGet(c => c.Message).Returns(new PaymentSucceededEvent(
            subPaymentId, "TXN-SUB", orderId.ToString(), UserId, 1_600_000m, "PayOs", "MonthlySubscription", DateTime.UtcNow));
        subCtx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await consumer.Consume(subCtx.Object);

        senderMock.Verify(s => s.Send(
            It.Is<ConfirmSubscriptionOrderCommand>(c =>
                c.OrderId == orderId &&
                c.PaidAmount == 1_600_000 &&
                c.PaymentTransactionId == subPaymentId),
            It.IsAny<CancellationToken>()), Times.Once);

        var topupCtx = new Mock<ConsumeContext<PaymentSucceededEvent>>();
        topupCtx.SetupGet(c => c.Message).Returns(new PaymentSucceededEvent(
            Guid.NewGuid(), "TXN-TOPUP", orderId.ToString(), UserId, 200_000m, "Vnpay", "WalletTopup", DateTime.UtcNow));
        topupCtx.SetupGet(c => c.CancellationToken).Returns(CancellationToken.None);

        await consumer.Consume(topupCtx.Object);

        senderMock.VerifyNoOtherCalls();
    }

    private sealed class AuthTestServerCallContext : ServerCallContext
    {
        private readonly IDictionary<object, object> _userState = new Dictionary<object, object>();
        private readonly string _method;
        private readonly Metadata _headers;

        public AuthTestServerCallContext(HttpContext httpContext, string method, Metadata headers)
        {
            _userState["__HttpContext"] = httpContext;
            _method = method;
            _headers = headers;
        }

        protected override string MethodCore => _method;
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => _headers;
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => new();
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());
        protected override IDictionary<object, object> UserStateCore => _userState;
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotImplementedException();
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }
}
