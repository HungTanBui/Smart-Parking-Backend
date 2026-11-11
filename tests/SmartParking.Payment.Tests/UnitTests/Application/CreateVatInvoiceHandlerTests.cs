using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using Xunit;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class CreateVatInvoiceHandlerTests
{
    private readonly Mock<ISender> _senderMock = new();
    private readonly Mock<IPaymentRepository> _paymentRepoMock = new();
    private readonly Mock<IReceiptRepository> _receiptRepoMock = new();
    private readonly Mock<IVatInvoiceRepository> _vatInvoiceRepoMock = new();
    private readonly Mock<IInvoiceAuditLogRepository> _auditRepoMock = new();
    private readonly Mock<INumberToWordsConverter> _wordsConverterMock = new();
    private readonly Mock<IVatInvoiceHtmlRenderer> _htmlRendererMock = new();
    private readonly Mock<IVatInvoiceEmailService> _emailServiceMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();

    private readonly CreateVatInvoiceHandler _handler;
    private readonly CreateVatInvoiceCommandValidator _validator = new();

    public CreateVatInvoiceHandlerTests()
    {
        _handler = new CreateVatInvoiceHandler(
            _senderMock.Object,
            _paymentRepoMock.Object,
            _receiptRepoMock.Object,
            _vatInvoiceRepoMock.Object,
            _auditRepoMock.Object,
            _wordsConverterMock.Object,
            _htmlRendererMock.Object,
            _emailServiceMock.Object,
            _uowMock.Object,
            NullLogger<CreateVatInvoiceHandler>.Instance);
    }

    [Fact]
    public async Task Handle_WhenPaymentNotFound_ShouldThrowNotFoundException()
    {
        var command = new CreateVatInvoiceCommand(
            Guid.NewGuid(),
            "CTY ABC",
            "0312345678",
            "123 Nguyen Hue",
            "acc@abc.com");

        _paymentRepoMock.Setup(x => x.GetByIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransaction?)null);

        var act = () => _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage(PaymentMessages.PaymentNotFound);
    }

    [Fact]
    public async Task Handle_WhenPaymentNotCompleted_ShouldThrowBadRequestException()
    {
        var payment = PaymentTransaction.Create(
            "REF_PENDING",
            50000m,
            "Thanh toan do xe",
            PaymentMethod.Vnpay,
            PaymentType.SessionFee);

        var command = new CreateVatInvoiceCommand(
            payment.Id,
            "CTY ABC",
            "0312345678",
            "123 Nguyen Hue",
            "acc@abc.com");

        _paymentRepoMock.Setup(x => x.GetByIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);

        var act = () => _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage(PaymentMessages.PaymentNotCompleted);
    }

    [Fact]
    public async Task Handle_WhenInvoiceAlreadyExists_ShouldReturnExistingInvoiceWithoutDuplicating()
    {
        var payment = PaymentTransaction.Create(
            "REF_SUCCESS",
            100000m,
            "Thanh toan do xe",
            PaymentMethod.Vnpay,
            PaymentType.SessionFee);
        payment.MarkAsSuccess("VNPAY123", "NCB", "123", "ATM", "00", DateTime.UtcNow);

        var existingInvoice = VatInvoice.Create(
            "0000005",
            "1C26TMM",
            payment.Id,
            null,
            null,
            "CÔNG TY CỔ PHẦN SMART PARKING VIỆT NAM",
            "0318999888",
            "Khu Công Nghệ Cao, TP. Thủ Đức",
            "1900 8888",
            "CTY ABC",
            "0312345678",
            "123 Nguyen Hue",
            "acc@abc.com",
            null,
            100000m,
            0.08m,
            "Một trăm nghìn đồng chẵn.");

        var command = new CreateVatInvoiceCommand(
            payment.Id,
            "CTY ABC",
            "0312345678",
            "123 Nguyen Hue",
            "acc@abc.com");

        _paymentRepoMock.Setup(x => x.GetByIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);

        _vatInvoiceRepoMock.Setup(x => x.GetByPaymentIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingInvoice);

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.InvoiceNumber.Should().Be("0000005");
        _vatInvoiceRepoMock.Verify(x => x.AddAsync(It.IsAny<VatInvoice>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenValidCompletedPayment_ShouldCreateInvoiceAndAudit()
    {
        var payment = PaymentTransaction.Create(
            "REF_SUCCESS_NEW",
            108000m,
            "Thanh toan phi gui xe",
            PaymentMethod.PayOs,
            PaymentType.MonthlySubscription);
        payment.MarkAsSuccess("PAYOS999", "0000", "999", "VietQR", "00", DateTime.UtcNow);

        var command = new CreateVatInvoiceCommand(
            payment.Id,
            "CÔNG TY TNHH MINH ANH",
            "0312345678-001",
            "456 Lê Lợi, Quận 1",
            "ketoan@minhanh.vn",
            "Minh Anh",
            0.08m);

        _paymentRepoMock.Setup(x => x.GetByIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);

        _vatInvoiceRepoMock.Setup(x => x.GetByPaymentIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((VatInvoice?)null);

        _receiptRepoMock.Setup(x => x.GetByPaymentIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentReceipt?)null);
        _receiptRepoMock.Setup(x => x.GetNextSequenceForDateAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        _vatInvoiceRepoMock.Setup(x => x.GetNextInvoiceNumberSequenceAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(7);

        _wordsConverterMock.Setup(x => x.ConvertToVietnameseWords(payment.Amount))
            .Returns("Một trăm linh tám nghìn đồng chẵn.");

        _htmlRendererMock.Setup(x => x.RenderVatInvoiceHtml(It.IsAny<VatInvoice>(), It.IsAny<PaymentTransaction>()))
            .Returns("<html>Rendered Invoice</html>");

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.InvoiceNumber.Should().Be("0000007");
        result.BuyerCompanyName.Should().Be("CÔNG TY TNHH MINH ANH");
        result.BuyerTaxCode.Should().Be("0312345678-001");
        result.TotalAmount.Should().Be(108000m);

        _vatInvoiceRepoMock.Verify(x => x.AddAsync(It.IsAny<VatInvoice>(), It.IsAny<CancellationToken>()), Times.Once);
        _auditRepoMock.Verify(x => x.AddAsync(It.IsAny<InvoiceAuditLog>(), It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _emailServiceMock.Verify(x => x.SendVatInvoiceEmailAsync(It.IsAny<VatInvoice>(), "<html>Rendered Invoice</html>", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("ABC1234567")]
    [InlineData("0312345678-")]
    [InlineData("0312345678-01")]
    public void Validator_WhenTaxCodeFormatIsInvalid_ShouldFailValidation(string invalidTaxCode)
    {
        var command = new CreateVatInvoiceCommand(
            Guid.NewGuid(),
            "CTY ABC",
            invalidTaxCode,
            "123 Nguyen Hue",
            "test@abc.vn");

        var validationResult = _validator.Validate(command);
        validationResult.IsValid.Should().BeFalse();
        validationResult.Errors.Should().Contain(e => e.PropertyName == nameof(CreateVatInvoiceCommand.BuyerTaxCode));
    }

    [Theory]
    [InlineData("0312345678")]
    [InlineData("0312345678-001")]
    public void Validator_WhenTaxCodeFormatIsValid_ShouldPassValidation(string validTaxCode)
    {
        var command = new CreateVatInvoiceCommand(
            Guid.NewGuid(),
            "CTY ABC",
            validTaxCode,
            "123 Nguyen Hue",
            "test@abc.vn");

        var validationResult = _validator.Validate(command);
        validationResult.IsValid.Should().BeTrue();
    }
}
