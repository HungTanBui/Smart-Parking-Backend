using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Features.InvoiceAudits.Commands.RecordInvoiceAudit;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using Xunit;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class RecordInvoiceAuditHandlerTests
{
    private readonly Mock<IInvoiceAuditLogRepository> _auditRepoMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();
    private readonly RecordInvoiceAuditHandler _handler;
    private readonly RecordInvoiceAuditCommandValidator _validator = new();

    public RecordInvoiceAuditHandlerTests()
    {
        _handler = new RecordInvoiceAuditHandler(
            _auditRepoMock.Object,
            _uowMock.Object,
            NullLogger<RecordInvoiceAuditHandler>.Instance);
    }

    [Fact]
    public async Task Handle_WhenValidCommand_ShouldSaveAuditAndReturnDto()
    {
        var paymentId = Guid.NewGuid();
        var command = new RecordInvoiceAuditCommand(
            Action: InvoiceAuditAction.ViewReceiptHtml,
            PaymentId: paymentId,
            InvoiceId: null,
            Details: "In biên lai tại trạm ra",
            ActorEmail: "staff@smartparking.vn",
            IpAddress: "192.168.1.100",
            UserAgent: "Kiosk POS Terminal");

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.Action.Should().Be(InvoiceAuditAction.ViewReceiptHtml);
        result.PaymentId.Should().Be(paymentId);
        result.ActorEmail.Should().Be("staff@smartparking.vn");
        result.Details.Should().Be("In biên lai tại trạm ra");

        _auditRepoMock.Verify(x => x.AddAsync(It.Is<InvoiceAuditLog>(l => l.Action == InvoiceAuditAction.ViewReceiptHtml), It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Validator_WhenPaymentIdEmpty_ShouldFailValidation()
    {
        var command = new RecordInvoiceAuditCommand(
            Action: InvoiceAuditAction.IssueVatInvoice,
            PaymentId: Guid.Empty);

        var result = _validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(RecordInvoiceAuditCommand.PaymentId));
    }

    [Fact]
    public void Validator_WhenActorEmailInvalid_ShouldFailValidation()
    {
        var command = new RecordInvoiceAuditCommand(
            Action: InvoiceAuditAction.IssueVatInvoice,
            PaymentId: Guid.NewGuid(),
            ActorEmail: "not-an-email");

        var result = _validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(RecordInvoiceAuditCommand.ActorEmail));
    }
}

