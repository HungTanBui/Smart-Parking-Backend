using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptHtmlByPaymentId;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class ReceiptHtmlEdgeCaseTests
{
    private readonly Mock<ISender> _sender = new();
    private readonly Mock<IPaymentRepository> _payments = new();
    private readonly Mock<IReceiptRepository> _receipts = new();
    private readonly Mock<IReceiptHtmlRenderer> _renderer = new();
    private readonly Mock<IInvoiceAuditLogRepository> _audit = new();
    private readonly Mock<IUnitOfWork> _uow = new();

    /// <summary>Creates the handler with controlled collaborators.</summary>
    /// <returns>The handler.</returns>
    private GetReceiptHtmlByPaymentIdHandler Handler() => new(_sender.Object, _payments.Object, _receipts.Object, _renderer.Object, _audit.Object, _uow.Object, NullLogger<GetReceiptHtmlByPaymentIdHandler>.Instance);

    /// <summary>Checks a missing payment is rejected before receipt creation or auditing.</summary>
    /// <returns>The handler assertion task.</returns>
    [Fact]
    public async Task Handle_MissingPayment_ThrowsPaymentNotFoundWithoutSideEffects()
    {
        var act = () => Handler().Handle(new(Guid.NewGuid()), default);
        (await act.Should().ThrowAsync<NotFoundException>()).Which.ErrorCode.Should().Be(ErrorCodes.PaymentNotFound);
        _sender.VerifyNoOtherCalls(); _receipts.VerifyNoOtherCalls(); _audit.VerifyNoOtherCalls(); _uow.VerifyNoOtherCalls();
    }

    /// <summary>Checks receipt rendering reuses existing receipts or auto-issues once and records the view actor.</summary>
    /// <param name="exists">Whether the receipt already exists.</param>
    /// <param name="explicitActor">Whether the caller supplied an actor.</param>
    /// <returns>The handler assertion task.</returns>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Handle_ReceiptAvailable_RendersAndSavesViewAudit(bool exists, bool explicitActor)
    {
        var owner = Guid.NewGuid(); var actor = explicitActor ? Guid.NewGuid() : (Guid?)null;
        var payment = PaymentTransaction.Create("TX", 100, "Parking", PaymentMethod.Wallet, PaymentType.SessionFee, userId: owner);
        var receipt = PaymentReceipt.Create("REC", payment.Id, null, owner, "Name", "51A12345", 100, PaymentMethod.Wallet, PaymentType.SessionFee);
        using var cts = new CancellationTokenSource();
        _payments.Setup(p => p.GetByIdAsync(payment.Id, cts.Token)).ReturnsAsync(payment);
        if (exists) _receipts.Setup(r => r.GetByPaymentIdAsync(payment.Id, cts.Token)).ReturnsAsync(receipt);
        else _receipts.SetupSequence(r => r.GetByPaymentIdAsync(payment.Id, cts.Token)).ReturnsAsync((PaymentReceipt?)null).ReturnsAsync(receipt);
        _sender.Setup(s => s.Send(It.IsAny<IRequest<PaymentReceiptDto>>(), cts.Token)).ReturnsAsync((PaymentReceiptDto)null!);
        _renderer.Setup(r => r.RenderReceiptHtml(receipt, payment)).Returns("<html>receipt</html>");
        var query = new GetReceiptHtmlByPaymentIdQuery(payment.Id, actor, "actor@example.test", "127.0.0.1", "test-agent");
        (await Handler().Handle(query, cts.Token)).Should().Be("<html>receipt</html>");
        _sender.Verify(s => s.Send(It.Is<IRequest<PaymentReceiptDto>>(r => r is CreateReceiptCommand && ((CreateReceiptCommand)r).PaymentId == payment.Id && ((CreateReceiptCommand)r).ActorId == actor), cts.Token), exists ? Times.Never() : Times.Once());
        _audit.Verify(a => a.AddAsync(It.Is<InvoiceAuditLog>(l => l.PaymentId == payment.Id && l.ActorId == (actor ?? owner) && l.Action == InvoiceAuditAction.ViewReceiptHtml && l.ActorEmail == query.ActorEmail && l.IpAddress == query.IpAddress && l.UserAgent == query.UserAgent && l.Details!.Contains(receipt.ReceiptNumber)), cts.Token), Times.Once);
        _uow.Verify(u => u.SaveChangesAsync(cts.Token), Times.Once);
    }

    /// <summary>Checks an unsuccessful auto-issue is reported without saving a fabricated view.</summary>
    /// <returns>The handler assertion task.</returns>
    [Fact]
    public async Task Handle_AutoIssueStillMissing_ThrowsReceiptNotFound()
    {
        var payment = PaymentTransaction.Create("TX", 100, "Parking");
        _payments.Setup(p => p.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(payment);
        _sender.Setup(s => s.Send(It.IsAny<IRequest<PaymentReceiptDto>>(), It.IsAny<CancellationToken>())).ReturnsAsync((PaymentReceiptDto)null!);
        var act = () => Handler().Handle(new(payment.Id), default);
        (await act.Should().ThrowAsync<NotFoundException>()).Which.ErrorCode.Should().Be(ErrorCodes.ReceiptNotFound);
        _receipts.Verify(r => r.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _renderer.VerifyNoOtherCalls(); _audit.VerifyNoOtherCalls(); _uow.VerifyNoOtherCalls();
    }
}
