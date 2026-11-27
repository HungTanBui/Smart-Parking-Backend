using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.Payments.Commands.RecordSessionCashPayment;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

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

    /// <summary>
    /// Creates the handler under test.
    /// </summary>
    /// <returns>A configured <see cref="RecordInternalSessionCashPaymentHandler"/>.</returns>
    private RecordInternalSessionCashPaymentHandler CreateHandler() => new(
        _paymentRepoMock.Object,
        _parkingLotGatewayMock.Object,
        _unitOfWorkMock.Object,
        NullLogger<RecordInternalSessionCashPaymentHandler>.Instance,
        _senderMock.Object);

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
}
