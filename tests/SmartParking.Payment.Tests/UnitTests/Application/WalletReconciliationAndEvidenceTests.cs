using FluentAssertions;
using Grpc.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.API.Grpc;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPaymentByBookingId;
using SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Grpc.Security;
using WalletEntity = SmartParking.Payment.Domain.Entities.Wallet;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class WalletReconciliationAndEvidenceTests
{
    private readonly Mock<IWalletRepository> _walletRepoMock = new();
    private readonly Mock<IPaymentRepository> _paymentRepoMock = new();
    private readonly Mock<IBookingServiceGateway> _bookingGatewayMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();

    private static BookingDetails MakePendingBooking(Guid bookingId, Guid userId, long amount = 50_000, string code = "RES-20261123-000001") =>
        new(
            Id: bookingId,
            Code: code,
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "A-01",
            PlateNumber: "51A-12345",
            Status: "Pending",
            TotalAmount: amount,
            IsHoldExpired: false,
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(10));

    /// <summary>Keeps an uncertain debit pending reconciliation.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WhenConfirmTimesOut_ShouldKeepPendingReconciliationWithoutRefunding()
    {
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = WalletEntity.Create(userId);
        wallet.SetPin("test-hash");
        var pinHasher = new Mock<IPinHasher>();
        pinHasher.Setup(h => h.VerifyPin("012345", "test-hash")).Returns(true);
        wallet.Deposit(100_000m);

        PaymentTransaction? savedPayment = null;
        _paymentRepoMock.Setup(p => p.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentTransaction, CancellationToken>((tx, _) => savedPayment = tx)
            .Returns(Task.CompletedTask);
        _walletRepoMock.Setup(w => w.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakePendingBooking(bookingId, userId));
        _bookingGatewayMock.Setup(b => b.ConfirmBookingWithOutcomeAsync(
                bookingId, It.IsAny<Guid>(), 50_000, "BookingDeposit", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingConfirmationResult(BookingConfirmationStatus.Uncertain, "DeadlineExceeded"));

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _uowMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance, pinHasher.Object);

        var response = await handler.Handle(new PayBookingWithWalletCommand(userId, bookingId, Pin: "012345"), CancellationToken.None);

        response.Status.Should().Be("Confirming");
        wallet.Balance.Should().Be(50_000m);
        savedPayment.Should().NotBeNull();
        savedPayment!.NeedsBookingReconciliation.Should().BeTrue();
        _walletRepoMock.Verify(r => r.AddTransactionAsync(
            It.Is<WalletTransaction>(t => t.TransactionType == WalletTransactionType.Refund),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>Returns the existing payment when a customer retries during reconciliation.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WhenUserClicksAgainDuringReconciliation_ShouldNotDoubleDeduct()
    {
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = WalletEntity.Create(userId);
        wallet.Deposit(200_000m);
        wallet.Deduct(50_000m); // already deducted once

        var existingTx = PaymentTransaction.Create(
            "PAY_RES_EXISTING", 50_000m, "Hold A-01",
            PaymentMethod.Wallet, PaymentType.BookingDeposit, bookingId.ToString(), userId);
        existingTx.MarkAsCompleted("PAY_RES_EXISTING", "WALLET", "PAY_RES_EXISTING", "INTERNAL_WALLET", "00", DateTime.UtcNow);
        existingTx.MarkPendingBookingReconciliation("Timeout");

        _walletRepoMock.Setup(w => w.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        _paymentRepoMock.Setup(p => p.GetCompletedByOrderReferenceIdAsync(
                bookingId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { existingTx });

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _uowMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance, Mock.Of<IPinHasher>());

        // 1. Booking still Pending -> returns Confirming without charging wallet again
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakePendingBooking(bookingId, userId));

        var retryStillPending = await handler.Handle(new PayBookingWithWalletCommand(userId, bookingId), CancellationToken.None);
        retryStillPending.Status.Should().Be("Confirming");
        retryStillPending.PaymentId.Should().Be(existingTx.Id);
        wallet.Balance.Should().Be(150_000m);

        // 2. Booking now Confirmed -> clears reconciliation flag and returns Completed without charging again
        var confirmedBooking = MakePendingBooking(bookingId, userId) with
        {
            Status = "Confirmed",
            ConfirmedPaymentTransactionId = existingTx.Id
        };
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(confirmedBooking);

        var retryAfterCommit = await handler.Handle(new PayBookingWithWalletCommand(userId, bookingId), CancellationToken.None);
        retryAfterCommit.Status.Should().Be("Completed");
        existingTx.NeedsBookingReconciliation.Should().BeFalse();
        wallet.Balance.Should().Be(150_000m);
        _walletRepoMock.Verify(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WalletBookingReconciliationService_WhenBookingCommittedAfterTimeout_ShouldReconcileWithoutRefund()
    {
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var tx = PaymentTransaction.Create(
            "PAY_RES_REC1", 50_000m, "Hold A-01",
            PaymentMethod.Wallet, PaymentType.BookingDeposit, bookingId.ToString(), userId);
        tx.MarkAsCompleted("PAY_RES_REC1", "WALLET", "PAY_RES_REC1", "INTERNAL_WALLET", "00", DateTime.UtcNow);
        tx.MarkPendingBookingReconciliation("Timeout");

        _paymentRepoMock.Setup(p => p.GetTransactionsNeedingBookingReconciliationAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { tx });
        _bookingGatewayMock.Setup(b => b.ConfirmBookingWithOutcomeAsync(
                bookingId, tx.Id, 50_000, "BookingDeposit", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingConfirmationResult(BookingConfirmationStatus.Confirmed));

        var service = new WalletBookingReconciliationService(
            _paymentRepoMock.Object,
            _walletRepoMock.Object,
            _bookingGatewayMock.Object,
            _uowMock.Object,
            NullLogger<WalletBookingReconciliationService>.Instance);

        var resolved = await service.ReconcilePendingAsync(CancellationToken.None);

        resolved.Should().Be(1);
        tx.NeedsBookingReconciliation.Should().BeFalse();
        tx.Status.Should().Be(PaymentStatus.Completed);
        _walletRepoMock.Verify(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task WalletBookingReconciliationService_WhenBookingDefinitivelyClosed_ShouldRefundOnce()
    {
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = WalletEntity.Create(userId);
        wallet.Deposit(50_000m);

        var tx = PaymentTransaction.Create(
            "PAY_RES_REF1", 50_000m, "Hold A-01",
            PaymentMethod.Wallet, PaymentType.BookingDeposit, bookingId.ToString(), userId);
        tx.MarkAsCompleted("PAY_RES_REF1", "WALLET", "PAY_RES_REF1", "INTERNAL_WALLET", "00", DateTime.UtcNow);
        tx.MarkPendingBookingReconciliation("Timeout");

        _paymentRepoMock.Setup(p => p.GetTransactionsNeedingBookingReconciliationAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { tx });
        _bookingGatewayMock.Setup(b => b.ConfirmBookingWithOutcomeAsync(
                bookingId, tx.Id, 50_000, "BookingDeposit", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingConfirmationResult(BookingConfirmationStatus.Rejected, "Booking cancelled"));
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(MakePendingBooking(bookingId, userId) with { Status = "Cancelled" });
        _walletRepoMock.Setup(w => w.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        _walletRepoMock.SetupSequence(w => w.HasRefundForReferenceAsync(wallet.Id, tx.TransactionReference, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false)
            .ReturnsAsync(true);

        var service = new WalletBookingReconciliationService(
            _paymentRepoMock.Object,
            _walletRepoMock.Object,
            _bookingGatewayMock.Object,
            _uowMock.Object,
            NullLogger<WalletBookingReconciliationService>.Instance);

        var resolved = await service.ReconcilePendingAsync(CancellationToken.None);

        resolved.Should().Be(1);
        wallet.Balance.Should().Be(100_000m);
        tx.Status.Should().Be(PaymentStatus.Failed);
        tx.NeedsBookingReconciliation.Should().BeFalse();

        // Duplicate refund call on the same reference credits 0
        var secondRefund = await BookingDepositRefunds.RefundAsync(
            _paymentRepoMock.Object, _walletRepoMock.Object, tx, 100, "duplicate check",
            NullLogger.Instance, CancellationToken.None);
        secondRefund.Should().Be(0m);
        wallet.Balance.Should().Be(100_000m);
    }

    [Fact]
    public async Task WalletBookingReconciliationService_WhenBookingStillUnreachable_ShouldNotRefundPrematurely()
    {
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var tx = PaymentTransaction.Create(
            "PAY_RES_UNCERTAIN", 50_000m, "Hold A-01",
            PaymentMethod.Wallet, PaymentType.BookingDeposit, bookingId.ToString(), userId);
        tx.MarkAsCompleted("PAY_RES_UNCERTAIN", "WALLET", "PAY_RES_UNCERTAIN", "INTERNAL_WALLET", "00", DateTime.UtcNow);
        tx.MarkPendingBookingReconciliation("Timeout");

        _paymentRepoMock.Setup(p => p.GetTransactionsNeedingBookingReconciliationAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { tx });
        _bookingGatewayMock.Setup(b => b.ConfirmBookingWithOutcomeAsync(
                bookingId, tx.Id, 50_000, "BookingDeposit", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingConfirmationResult(BookingConfirmationStatus.Uncertain, "Unavailable"));

        var service = new WalletBookingReconciliationService(
            _paymentRepoMock.Object,
            _walletRepoMock.Object,
            _bookingGatewayMock.Object,
            _uowMock.Object,
            NullLogger<WalletBookingReconciliationService>.Instance);

        var resolved = await service.ReconcilePendingAsync(CancellationToken.None);

        resolved.Should().Be(0);
        tx.NeedsBookingReconciliation.Should().BeTrue();
        tx.RetryCount.Should().Be(1);
        tx.Status.Should().Be(PaymentStatus.Completed);
        _walletRepoMock.Verify(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetPaymentByBookingId_ShouldFilterByPaymentTypeAndSpecificPaymentId()
    {
        var orderId = Guid.NewGuid().ToString();
        var subTx = PaymentTransaction.Create(
            "TXN_SUB_01", 1_600_000m, "Ve thang",
            PaymentMethod.PayOs, PaymentType.MonthlySubscription, orderId, Guid.NewGuid());
        subTx.MarkAsCompleted("TXN_SUB_01", "PAYOS", "B1", "QR", "00", DateTime.UtcNow);

        _paymentRepoMock.Setup(p => p.GetCompletedByOrderReferenceIdAsync(
                orderId, PaymentType.MonthlySubscription, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { subTx });
        _paymentRepoMock.Setup(p => p.GetByIdAsync(subTx.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(subTx);

        var handler = new GetPaymentByBookingIdHandler(_paymentRepoMock.Object);

        // Matching PaymentType returns transaction
        var subResult = await handler.Handle(
            new GetPaymentByBookingIdQuery(orderId, "MonthlySubscription"), CancellationToken.None);
        subResult.Should().NotBeNull();
        subResult!.PaymentType.Should().Be("MonthlySubscription");
        subResult.PaymentId.Should().Be(subTx.Id);

        // Cross-type lookup with wrong PaymentType returns null
        var crossType = await handler.Handle(
            new GetPaymentByBookingIdQuery(orderId, "BookingDeposit", subTx.Id), CancellationToken.None);
        crossType.Should().BeNull();
    }

    [Fact]
    public async Task PaymentInternalPortInterceptor_ShouldEnforceBookingCallerForSettleRefund()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Kestrel:Endpoints:gRpc:Url"] = "http://0.0.0.0:5107",
                ["InternalGrpc:SharedSecret"] = "payment-secret-key",
                ["InternalGrpc:RequireAuth"] = "true"
            })
            .Build();

        var interceptor = new InternalPortInterceptor(config);
        var http = new DefaultHttpContext();
        http.Connection.LocalPort = 5107;

        var badCtx = new PaymentAuthTestContext(http, "/payment.PaymentGrpc/SettleReservationRefund", new Metadata
        {
            { InternalGrpcAuthHelper.ServiceNameHeader, "Session" },
            { InternalGrpcAuthHelper.ServiceKeyHeader, "payment-secret-key" }
        });

        await FluentActions.Invoking(() =>
                interceptor.UnaryServerHandler("req", badCtx, (_, _) => Task.FromResult("ok")))
            .Should().ThrowAsync<RpcException>()
            .Where(e => e.StatusCode == StatusCode.PermissionDenied);

        var okCtx = new PaymentAuthTestContext(http, "/payment.PaymentGrpc/SettleReservationRefund", new Metadata
        {
            { InternalGrpcAuthHelper.ServiceNameHeader, "Booking" },
            { InternalGrpcAuthHelper.ServiceKeyHeader, "payment-secret-key" }
        });

        var result = await interceptor.UnaryServerHandler("req", okCtx, (_, _) => Task.FromResult("settled"));
        result.Should().Be("settled");
    }

    private sealed class PaymentAuthTestContext : ServerCallContext
    {
        private readonly IDictionary<object, object> _userState = new Dictionary<object, object>();
        private readonly string _method;
        private readonly Metadata _headers;

        public PaymentAuthTestContext(HttpContext httpContext, string method, Metadata headers)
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
