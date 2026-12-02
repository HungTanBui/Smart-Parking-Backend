using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.Payments.Commands.RecordSessionCashPayment;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Application.Features.Wallet.Commands.AuthorizeVehicleAutoPayment;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Payment.Tests.UnitTests.Application;

/// <summary>
/// Unit tests for <see cref="RecordInternalSessionCashPaymentHandler"/>.
/// </summary>
public class RecordInternalSessionCashPaymentHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock = new();
    private readonly Mock<IParkingLotGateway> _parkingLotGatewayMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<IWalletRepository> _walletRepoMock = new();

    /// <summary>
    /// Creates the handler under test.
    /// </summary>
    /// <returns>A configured <see cref="RecordInternalSessionCashPaymentHandler"/>.</returns>
    private RecordInternalSessionCashPaymentHandler CreateHandler() => new(
        _paymentRepoMock.Object,
        _parkingLotGatewayMock.Object,
        _unitOfWorkMock.Object,
        NullLogger<RecordInternalSessionCashPaymentHandler>.Instance,
        _senderMock.Object,
        walletRepository: _walletRepoMock.Object);

    /// <summary>
    /// Verifies non-positive session fees are ignored without writing to the ledger.
    /// </summary>
    [Fact]
    public async Task Handle_WhenAmountIsZero_ShouldReturnEmptyWithoutPersisting()
    {
        var handler = CreateHandler();

        var result = await handler.Handle(
            new RecordInternalSessionCashPaymentCommand(Guid.NewGuid(), Guid.NewGuid(), 0m),
            CancellationToken.None);

        result.PaymentId.Should().Be(Guid.Empty);
        result.AlreadyRecorded.Should().BeFalse();
        _paymentRepoMock.Verify(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies a completed Cash/SessionFee transaction, receipt, and revenue notification are recorded on check-out.
    /// </summary>
    [Fact]
    public async Task Handle_WhenUnpaidNonZeroSession_ShouldRecordCompletedCashPaymentAndNotifyLot()
    {
        var sessionId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var paidAtUtc = new DateTime(2026, 11, 27, 9, 30, 0, DateTimeKind.Utc);
        PaymentTransaction? saved = null;

        _paymentRepoMock
            .Setup(r => r.GetCompletedByOrderReferenceIdAsync(sessionId.ToString(), PaymentType.SessionFee, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());
        _paymentRepoMock
            .Setup(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentTransaction, CancellationToken>((p, _) => saved = p)
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(
            new RecordInternalSessionCashPaymentCommand(sessionId, lotId, 45_000m, staffId, ownerId, "51H-123.45", paidAtUtc),
            CancellationToken.None);

        saved.Should().NotBeNull();
        saved!.Amount.Should().Be(45_000m);
        saved.PaymentMethod.Should().Be(PaymentMethod.Cash);
        saved.PaymentType.Should().Be(PaymentType.SessionFee);
        saved.Status.Should().Be(PaymentStatus.Completed);
        saved.OrderReferenceId.Should().Be(sessionId.ToString());
        saved.LotId.Should().Be(lotId);
        saved.UserId.Should().Be(ownerId);
        saved.PayDate.Should().Be(paidAtUtc);

        result.AlreadyRecorded.Should().BeFalse();
        result.PaymentId.Should().Be(saved.Id);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _senderMock.Verify(s => s.Send(It.Is<CreateReceiptCommand>(c => c.PaymentId == saved.Id && c.ActorId == staffId), It.IsAny<CancellationToken>()), Times.Once);
        _parkingLotGatewayMock.Verify(g => g.NotifyLotRevenueChangedAsync(lotId, "cash_payment", It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Verifies the agreed minimum balance, full-fee coverage and retry deduplication.
    /// </summary>
    /// <param name="balance">Wallet balance before checkout.</param>
    /// <param name="fee">Final session fee.</param>
    /// <param name="usesWallet">Whether the charge can use the wallet.</param>
    [Theory]
    [InlineData(49_999, 30_000, false)]
    [InlineData(50_000, 30_000, true)]
    [InlineData(50_000, 50_001, false)]
    public async Task Handle_AutoPay_UsesEligibleWalletAtMostOnce(int balance, int fee, bool usesWallet)
    {
        var ownerId = Guid.NewGuid();
        var wallet = SmartParking.Payment.Domain.Entities.Wallet.Create(ownerId);
        wallet.SetPin("hashed-pin");
        wallet.Deposit(balance);
        var request = new RecordInternalSessionCashPaymentCommand(Guid.NewGuid(), Guid.NewGuid(), fee, OwnerUserId: ownerId, TryWallet: true);
        var payments = new List<PaymentTransaction>();
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(ownerId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        _paymentRepoMock.Setup(r => r.GetCompletedByOrderReferenceIdAsync(request.SessionId.ToString(), PaymentType.SessionFee, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payments);
        _paymentRepoMock.Setup(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentTransaction, CancellationToken>((payment, _) => payments.Add(payment))
            .Returns(Task.CompletedTask);

        var result = await CreateHandler().Handle(request, CancellationToken.None);
        var replay = await CreateHandler().Handle(request with { TryWallet = false }, CancellationToken.None);

        result.PaidWithWallet.Should().Be(usesWallet);
        replay.PaidWithWallet.Should().Be(usesWallet);
        replay.AlreadyRecorded.Should().BeTrue();
        replay.PaymentId.Should().Be(result.PaymentId);
        wallet.Balance.Should().Be(usesWallet ? balance - fee : balance);
        payments.Should().ContainSingle().Which.PaymentMethod.Should().Be(usesWallet ? PaymentMethod.Wallet : PaymentMethod.Cash);
        _walletRepoMock.Verify(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), usesWallet ? Times.Once() : Times.Never());
    }

    /// <summary>Verifies activation shares the wallet balance threshold and PIN lockout.</summary>
    [Fact]
    public async Task Authorize_RequiresMinimumBalanceAndLocksAfterFiveInvalidPins()
    {
        var ownerId = Guid.NewGuid();
        var wallet = SmartParking.Payment.Domain.Entities.Wallet.Create(ownerId);
        wallet.SetPin("hashed-pin");
        wallet.Deposit(49_999);
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(ownerId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        var hasher = new Mock<IPinHasher>();
        hasher.Setup(h => h.VerifyPin("123456", "hashed-pin")).Returns(true);
        var handler = new AuthorizeVehicleAutoPaymentHandler(_walletRepoMock.Object, _unitOfWorkMock.Object, hasher.Object);
        var validRequest = new AuthorizeVehicleAutoPaymentCommand(ownerId, "123456");

        (await handler.Handle(validRequest, CancellationToken.None)).Should().Contain("50.000");
        wallet.Deposit(1);
        (await handler.Handle(validRequest, CancellationToken.None)).Should().BeEmpty();
        for (var i = 0; i < 5; i++)
            (await handler.Handle(validRequest with { Pin = "999999" }, CancellationToken.None)).Should().NotBeEmpty();

        wallet.Status.Should().Be(WalletStatus.Locked);
        (await handler.Handle(validRequest, CancellationToken.None)).Should().NotBeEmpty();
    }

    /// <summary>
    /// Verifies an already recorded session payment returns the existing row idempotently.
    /// </summary>
    [Fact]
    public async Task Handle_WhenAlreadyRecorded_ShouldReturnExistingPaymentIdempotently()
    {
        var sessionId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var existing = PaymentTransaction.Create("CASH_EXISTING", 30_000m, "Existing", PaymentMethod.Cash, PaymentType.SessionFee, sessionId.ToString(), null, lotId);
        existing.MarkAsCompleted("CASH_EXISTING", "CASH", null, "CASH_AUTO_CHECKOUT", "00", DateTime.UtcNow);

        _paymentRepoMock
            .Setup(r => r.GetCompletedByOrderReferenceIdAsync(sessionId.ToString(), PaymentType.SessionFee, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { existing });

        var result = await CreateHandler().Handle(
            new RecordInternalSessionCashPaymentCommand(sessionId, lotId, 30_000m),
            CancellationToken.None);

        result.PaymentId.Should().Be(existing.Id);
        result.TransactionReference.Should().Be("CASH_EXISTING");
        result.AlreadyRecorded.Should().BeTrue();
        _paymentRepoMock.Verify(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Verifies the staff member who collected the fee is named as the audit actor before the payment is staged,
    /// so the internal gRPC call is not attributed to the system.
    /// </summary>
    [Fact]
    public async Task Handle_WithStaff_ShouldNameStaffAsAuditActorBeforeStagingPayment()
    {
        var sessionId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var actor = new Mock<IAuditActorOverride>();
        var calls = new List<string>();
        actor.Setup(a => a.Use(staffId, null)).Callback(() => calls.Add("actor"));
        _paymentRepoMock
            .Setup(r => r.GetCompletedByOrderReferenceIdAsync(sessionId.ToString(), PaymentType.SessionFee, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());
        _paymentRepoMock
            .Setup(r => r.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("add"))
            .Returns(Task.CompletedTask);
        var handler = new RecordInternalSessionCashPaymentHandler(
            _paymentRepoMock.Object,
            _parkingLotGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<RecordInternalSessionCashPaymentHandler>.Instance,
            _senderMock.Object,
            walletRepository: _walletRepoMock.Object,
            auditActor: actor.Object);

        await handler.Handle(
            new RecordInternalSessionCashPaymentCommand(sessionId, Guid.NewGuid(), 5_000m, staffId),
            CancellationToken.None);

        calls.Should().Equal("actor", "add");
    }

    /// <summary>
    /// Verifies no actor is named when Session sent no staff member (background reconciliation).
    /// </summary>
    [Fact]
    public async Task Handle_WithoutStaff_ShouldNotNameAnAuditActor()
    {
        var sessionId = Guid.NewGuid();
        var actor = new Mock<IAuditActorOverride>();
        _paymentRepoMock
            .Setup(r => r.GetCompletedByOrderReferenceIdAsync(sessionId.ToString(), PaymentType.SessionFee, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());
        var handler = new RecordInternalSessionCashPaymentHandler(
            _paymentRepoMock.Object,
            _parkingLotGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<RecordInternalSessionCashPaymentHandler>.Instance,
            _senderMock.Object,
            walletRepository: _walletRepoMock.Object,
            auditActor: actor.Object);

        await handler.Handle(
            new RecordInternalSessionCashPaymentCommand(sessionId, Guid.NewGuid(), 5_000m),
            CancellationToken.None);

        actor.Verify(a => a.Use(It.IsAny<Guid>(), It.IsAny<string?>()), Times.Never);
    }
}
