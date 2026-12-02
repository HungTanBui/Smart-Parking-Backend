using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Settings;
using SmartParking.Payment.Application.Features.VatInvoices.Commands.CreateVatInvoice;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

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

    private readonly VatInvoiceSettings _settings = new()
    {
        SellerName = "CÔNG TY CỔ PHẦN SMART PARKING VIỆT NAM",
        SellerTaxCode = "0318999888",
        SellerAddress = "Khu Công Nghệ Cao, TP. Thủ Đức, TP. Hồ Chí Minh",
        SellerPhone = "1900 8888",
        DefaultSerial = "1C26TMM",
        IndividualSerial = "1C26TML",
        DefaultVatRate = 0.10m
    };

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
            NullLogger<CreateVatInvoiceHandler>.Instance,
            _settings);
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
    public async Task Handle_WhenWalletTopupPayment_ShouldThrowBadRequest_VatNotApplicableForTopup()
    {
        var payment = PaymentTransaction.Create(
            "REF_TOPUP",
            200000m,
            "Nap tien vi",
            PaymentMethod.PayOs,
            PaymentType.WalletTopup);
        payment.MarkAsCompleted("PAYOS1", "0000", "1", "VietQR", "00", DateTime.UtcNow);

        var command = new CreateVatInvoiceCommand(
            payment.Id,
            BuyerEmail: "khach@example.com",
            InvoiceType: InvoiceType.Individual,
            BuyerPhone: "0901234567");

        _paymentRepoMock.Setup(x => x.GetByIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);

        var act = () => _handler.Handle(command, CancellationToken.None);

        (await act.Should().ThrowAsync<BadRequestException>())
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_VAT_NOT_APPLICABLE_FOR_TOPUP);

        _vatInvoiceRepoMock.Verify(x => x.AddAsync(It.IsAny<VatInvoice>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenInvoiceAlreadyExistsWithSameType_ShouldReturnExistingInvoiceAndResendToStoredEmail()
    {
        var payment = PaymentTransaction.Create(
            "REF_SUCCESS",
            110000m,
            "Thanh toan do xe",
            PaymentMethod.Vnpay,
            PaymentType.SessionFee);
        payment.MarkAsCompleted("VNPAY123", "NCB", "123", "ATM", "00", DateTime.UtcNow);

        var existingInvoice = VatInvoice.Create(
            "0000005",
            "1C26TMM",
            payment.Id,
            null,
            null,
            _settings.SellerName,
            _settings.SellerTaxCode,
            _settings.SellerAddress,
            _settings.SellerPhone,
            "CTY ABC",
            "0312345678",
            "123 Nguyen Hue",
            "acc@abc.com",
            null,
            110000m,
            0.10m,
            "Một trăm mười nghìn đồng chẵn.",
            InvoiceType.Corporate);

        var command = new CreateVatInvoiceCommand(
            payment.Id,
            "CTY ABC",
            "0312345678",
            "123 Nguyen Hue",
            "other@abc.com",
            InvoiceType: InvoiceType.Corporate);

        _paymentRepoMock.Setup(x => x.GetByIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _vatInvoiceRepoMock.Setup(x => x.GetByPaymentIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingInvoice);
        _htmlRendererMock.Setup(x => x.RenderVatInvoiceHtml(existingInvoice, payment))
            .Returns("<html>Existing</html>");

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.InvoiceNumber.Should().Be("0000005");
        _vatInvoiceRepoMock.Verify(x => x.AddAsync(It.IsAny<VatInvoice>(), It.IsAny<CancellationToken>()), Times.Never);
        _emailServiceMock.Verify(
            x => x.SendVatInvoiceEmailAsync(
                It.Is<VatInvoice>(i => i.BuyerEmail == "acc@abc.com"),
                "<html>Existing</html>",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_WhenInvoiceAlreadyExistsWithDifferentType_ShouldThrowConflictException()
    {
        var payment = PaymentTransaction.Create(
            "REF_CONFLICT",
            55000m,
            "Thanh toan do xe",
            PaymentMethod.PayOs,
            PaymentType.SessionFee);
        payment.MarkAsCompleted("PAYOS1", "0000", "1", "VietQR", "00", DateTime.UtcNow);

        var existingIndividual = VatInvoice.Create(
            "0000009",
            "1C26TML",
            payment.Id,
            null,
            null,
            _settings.SellerName,
            _settings.SellerTaxCode,
            _settings.SellerAddress,
            _settings.SellerPhone,
            null,
            null,
            null,
            "khach@example.com",
            "Nguyen Van A",
            55000m,
            0.10m,
            "Năm mươi lăm nghìn đồng chẵn.",
            InvoiceType.Individual,
            buyerPhone: "0901234567");

        var command = new CreateVatInvoiceCommand(
            payment.Id,
            "CTY ABC",
            "0312345678",
            "123 Nguyen Hue",
            "acc@abc.com",
            InvoiceType: InvoiceType.Corporate);

        _paymentRepoMock.Setup(x => x.GetByIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _vatInvoiceRepoMock.Setup(x => x.GetByPaymentIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingIndividual);

        var act = () => _handler.Handle(command, CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>())
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_VAT_INVOICE_TYPE_CONFLICT);
    }

    [Fact]
    public async Task Handle_WhenValidCorporatePayment_ShouldEnforceTenPercentVatAndCorporateSerial()
    {
        var payment = PaymentTransaction.Create(
            "REF_SUCCESS_CORP",
            110000m,
            "Thanh toan phi gui xe",
            PaymentMethod.PayOs,
            PaymentType.MonthlySubscription);
        payment.MarkAsCompleted("PAYOS999", "0000", "999", "VietQR", "00", DateTime.UtcNow);

        var command = new CreateVatInvoiceCommand(
            payment.Id,
            "CÔNG TY TNHH MINH ANH",
            "0312345678-001",
            "456 Lê Lợi, Quận 1",
            "ketoan@minhanh.vn",
            "Minh Anh",
            InvoiceType.Corporate);

        _paymentRepoMock.Setup(x => x.GetByIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _vatInvoiceRepoMock.Setup(x => x.GetByPaymentIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((VatInvoice?)null);
        _receiptRepoMock.Setup(x => x.GetByPaymentIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentReceipt?)null);
        _vatInvoiceRepoMock.Setup(x => x.GetNextInvoiceNumberSequenceAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(7);
        _wordsConverterMock.Setup(x => x.ConvertToVietnameseWords(payment.Amount))
            .Returns("Một trăm mười nghìn đồng chẵn.");
        _htmlRendererMock.Setup(x => x.RenderVatInvoiceHtml(It.IsAny<VatInvoice>(), It.IsAny<PaymentTransaction>()))
            .Returns("<html>Rendered Corporate Invoice</html>");

        var result = await _handler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.InvoiceType.Should().Be(InvoiceType.Corporate);
        result.InvoiceNumber.Should().Be("0000007");
        result.InvoiceSerial.Should().Be("1C26TMM");
        result.BuyerCompanyName.Should().Be("CÔNG TY TNHH MINH ANH");
        result.BuyerTaxCode.Should().Be("0312345678-001");
        result.VatRate.Should().Be(0.10m);
        result.PreTaxAmount.Should().Be(100000m);
        result.VatAmount.Should().Be(10000m);
        result.TotalAmount.Should().Be(110000m);

        _vatInvoiceRepoMock.Verify(x => x.AddAsync(It.IsAny<VatInvoice>(), It.IsAny<CancellationToken>()), Times.Once);
        _auditRepoMock.Verify(x => x.AddAsync(It.IsAny<InvoiceAuditLog>(), It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        _senderMock.Verify(x => x.Send(
            It.Is<SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt.CreateReceiptCommand>(c => c.ActorEmail == "ketoan@minhanh.vn"),
            It.IsAny<CancellationToken>()), Times.Once);
        _emailServiceMock.Verify(x => x.SendVatInvoiceEmailAsync(It.IsAny<VatInvoice>(), "<html>Rendered Corporate Invoice</html>", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenIndividualWithOptionalCitizenId_ShouldNullCompanyFields_RoundWholeVnd_AndMaskCccdInAudit()
    {
        var payment = PaymentTransaction.Create(
            "REF_IND_1",
            50000m,
            "Phi gui xe luot",
            PaymentMethod.Vnpay,
            PaymentType.SessionFee);
        payment.MarkAsCompleted("VNPAY99", "NCB", "99", "ATM", "00", DateTime.UtcNow);

        var rawCccd = "079099001234";
        var command = new CreateVatInvoiceCommand(
            PaymentId: payment.Id,
            BuyerCompanyName: "Ignored Co",
            BuyerTaxCode: "0312345678",
            BuyerAddress: "Ignored Addr",
            BuyerEmail: "cong.tac@example.com",
            BuyerName: "Nguyen Van Cong Tac",
            InvoiceType: InvoiceType.Individual,
            BuyerPhone: "0901 234 567",
            BuyerCitizenId: rawCccd);

        VatInvoice? savedInvoice = null;
        InvoiceAuditLog? savedAudit = null;

        _paymentRepoMock.Setup(x => x.GetByIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _vatInvoiceRepoMock.Setup(x => x.GetByPaymentIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((VatInvoice?)null);
        _receiptRepoMock.Setup(x => x.GetByPaymentIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PaymentReceipt.Create("REC1", payment.Id, null, null, null, null, 50000m, PaymentMethod.Vnpay, PaymentType.SessionFee));
        _vatInvoiceRepoMock.Setup(x => x.GetNextInvoiceNumberSequenceAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(12);
        _vatInvoiceRepoMock.Setup(x => x.AddAsync(It.IsAny<VatInvoice>(), It.IsAny<CancellationToken>()))
            .Callback<VatInvoice, CancellationToken>((inv, _) => savedInvoice = inv)
            .Returns(Task.CompletedTask);
        _auditRepoMock.Setup(x => x.AddAsync(It.IsAny<InvoiceAuditLog>(), It.IsAny<CancellationToken>()))
            .Callback<InvoiceAuditLog, CancellationToken>((log, _) => savedAudit = log)
            .Returns(Task.CompletedTask);
        _wordsConverterMock.Setup(x => x.ConvertToVietnameseWords(50000m)).Returns("Năm mươi nghìn đồng chẵn.");
        _htmlRendererMock.Setup(x => x.RenderVatInvoiceHtml(It.IsAny<VatInvoice>(), It.IsAny<PaymentTransaction>()))
            .Returns("<html>Individual</html>");

        var result = await _handler.Handle(command, CancellationToken.None);

        result.InvoiceType.Should().Be(InvoiceType.Individual);
        result.InvoiceSerial.Should().Be("1C26TML");
        result.InvoiceNumber.Should().Be("0000012");
        result.BuyerCompanyName.Should().BeNull();
        result.BuyerTaxCode.Should().BeNull();
        result.BuyerAddress.Should().BeNull();
        result.BuyerPhone.Should().Be("0901234567");
        result.BuyerCitizenId.Should().Be("********1234");
        result.VatRate.Should().Be(0.10m);
        result.PreTaxAmount.Should().Be(45455m);
        result.VatAmount.Should().Be(4545m);
        (result.PreTaxAmount + result.VatAmount).Should().Be(50000m);

        savedInvoice.Should().NotBeNull();
        savedInvoice!.BuyerCitizenId.Should().Be(rawCccd);
        savedAudit.Should().NotBeNull();
        savedAudit!.Details.Should().NotContain(rawCccd);
        savedAudit.Details.Should().Contain("********1234");
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("ABC1234567")]
    [InlineData("0312345678-")]
    [InlineData("0312345678-01")]
    public void Validator_WhenCorporateTaxCodeFormatIsInvalid_ShouldFailValidation(string invalidTaxCode)
    {
        var command = new CreateVatInvoiceCommand(
            Guid.NewGuid(),
            "CTY ABC",
            invalidTaxCode,
            "123 Nguyen Hue",
            "test@abc.vn",
            InvoiceType: InvoiceType.Corporate);

        var validationResult = _validator.Validate(command);
        validationResult.IsValid.Should().BeFalse();
        validationResult.Errors.Should().Contain(e => e.PropertyName == nameof(CreateVatInvoiceCommand.BuyerTaxCode));
    }

    [Theory]
    [InlineData("0312345678")]
    [InlineData("0312345678-001")]
    public void Validator_WhenCorporateTaxCodeFormatIsValid_ShouldPassValidation(string validTaxCode)
    {
        var command = new CreateVatInvoiceCommand(
            Guid.NewGuid(),
            "CTY ABC",
            validTaxCode,
            "123 Nguyen Hue",
            "test@abc.vn",
            InvoiceType: InvoiceType.Corporate);

        var validationResult = _validator.Validate(command);
        validationResult.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("0901234567", null)]
    [InlineData("+84901234567", "")]
    [InlineData("0987 654 321", "079099001234")]
    public void Validator_WhenIndividualWithValidPhoneAndOptionalCccd_ShouldPassWithoutTaxCodeOrAddress(string phone, string? cccd)
    {
        var command = new CreateVatInvoiceCommand(
            PaymentId: Guid.NewGuid(),
            BuyerCompanyName: null,
            BuyerTaxCode: null,
            BuyerAddress: null,
            BuyerEmail: "retail@example.com",
            BuyerName: "Khach le",
            InvoiceType: InvoiceType.Individual,
            BuyerPhone: phone,
            BuyerCitizenId: cccd);

        var result = _validator.Validate(command);
        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("", "079099001234", nameof(CreateVatInvoiceCommand.BuyerPhone))]
    [InlineData("12345", null, nameof(CreateVatInvoiceCommand.BuyerPhone))]
    [InlineData("0901234567", "123456789", nameof(CreateVatInvoiceCommand.BuyerCitizenId))]
    [InlineData("0901234567", "07909900123A", nameof(CreateVatInvoiceCommand.BuyerCitizenId))]
    public void Validator_WhenIndividualHasInvalidPhoneOrCitizenId_ShouldFail(string phone, string? cccd, string expectedProperty)
    {
        var command = new CreateVatInvoiceCommand(
            PaymentId: Guid.NewGuid(),
            BuyerEmail: "retail@example.com",
            InvoiceType: InvoiceType.Individual,
            BuyerPhone: phone,
            BuyerCitizenId: cccd);

        var result = _validator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == expectedProperty);
    }
}
