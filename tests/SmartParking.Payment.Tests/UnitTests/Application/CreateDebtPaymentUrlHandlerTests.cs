using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateDebtPaymentUrl;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class CreateDebtPaymentUrlHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IPayosService> _payosServiceMock;
    private readonly Mock<IVnpayService> _vnpayServiceMock;
    private readonly CreateDebtPaymentUrlHandler _handler;

    public CreateDebtPaymentUrlHandlerTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _payosServiceMock = new Mock<IPayosService>();
        _vnpayServiceMock = new Mock<IVnpayService>();

        _handler = new CreateDebtPaymentUrlHandler(
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _payosServiceMock.Object,
            _vnpayServiceMock.Object,
            NullLogger<CreateDebtPaymentUrlHandler>.Instance);
    }

    [Fact]
    public async Task Handle_WithPayosMethod_ShouldSaveDebtTransactionAndReturnQrCode()
    {
        // Arrange
        var sessionId = "SES-20261105-01";
        var licensePlate = "51A-123.45";
        var command = new CreateDebtPaymentUrlCommand(
            SessionId: sessionId,
            LicensePlate: licensePlate,
            Amount: 60000m,
            PaymentMethod: PaymentMethod.PayOs,
            OrderInfo: "Thanh toan no",
            ReturnUrl: "http://localhost:5173/return",
            CancelUrl: "http://localhost:5173/cancel");

        var expectedResult = new CreatePayosLinkResult(
            Bin: "970415",
            AccountNumber: "1234567890",
            AccountName: "SMART PARKING CO",
            Amount: 60000,
            Description: "Thanh toan no",
            OrderCode: 123456789012,
            Currency: "VND",
            PaymentLinkId: "LINK_123",
            Status: "PENDING",
            CheckoutUrl: "https://pay.payos.vn/web/123",
            QrCode: "vietqr-data-string");

        _payosServiceMock
            .Setup(x => x.CreatePaymentLinkAsync(It.IsAny<CreatePayosLinkRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedResult);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.SessionId.Should().Be(sessionId);
        result.PaymentMethod.Should().Be(PaymentMethod.PayOs);
        result.Amount.Should().Be(60000m);
        result.PaymentUrl.Should().Be(expectedResult.CheckoutUrl);
        result.QrCode.Should().Be(expectedResult.QrCode);
        result.OrderCode.Should().BeGreaterThan(0);

        _paymentRepoMock.Verify(x => x.AddAsync(It.Is<PaymentTransaction>(t =>
            t.OrderReferenceId == sessionId &&
            t.PaymentType == PaymentType.DebtSettlement &&
            t.PaymentMethod == PaymentMethod.PayOs &&
            t.Amount == 60000m), It.IsAny<CancellationToken>()), Times.Once);

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WithVnpayMethod_ShouldSaveDebtTransactionAndReturnPaymentUrl()
    {
        // Arrange
        var sessionId = "SES-20261105-02";
        var licensePlate = "51A-999.99";
        var command = new CreateDebtPaymentUrlCommand(
            SessionId: sessionId,
            LicensePlate: licensePlate,
            Amount: 45000m,
            PaymentMethod: PaymentMethod.Vnpay,
            OrderInfo: "Thanh toan no",
            ReturnUrl: "http://localhost:5173/return");

        var expectedUrl = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html?vnp_Amount=4500000";

        _vnpayServiceMock
            .Setup(x => x.CreatePaymentUrl(It.IsAny<VnpayPaymentRequest>()))
            .Returns(expectedUrl);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.SessionId.Should().Be(sessionId);
        result.PaymentMethod.Should().Be(PaymentMethod.Vnpay);
        result.Amount.Should().Be(45000m);
        result.PaymentUrl.Should().Be(expectedUrl);
        result.QrCode.Should().BeNull();
        result.OrderCode.Should().BeNull();

        _paymentRepoMock.Verify(x => x.AddAsync(It.Is<PaymentTransaction>(t =>
            t.OrderReferenceId == sessionId &&
            t.PaymentType == PaymentType.DebtSettlement &&
            t.PaymentMethod == PaymentMethod.Vnpay &&
            t.Amount == 45000m), It.IsAny<CancellationToken>()), Times.Once);

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void Validator_WithInvalidInputs_ShouldHaveValidationErrors()
    {
        // Arrange
        var validator = new CreateDebtPaymentUrlCommandValidator(new ReturnUrlPolicy(new[] { "http://localhost:5173" }));

        var invalidCommand = new CreateDebtPaymentUrlCommand(
            SessionId: "",
            LicensePlate: "",
            Amount: -100,
            PaymentMethod: (PaymentMethod)99);

        // Act
        var result = validator.Validate(invalidCommand);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "SessionId" && e.ErrorMessage == PaymentMessages.SessionIdRequired);
        result.Errors.Should().Contain(e => e.PropertyName == "LicensePlate" && e.ErrorMessage == PaymentMessages.LicensePlateRequired);
        result.Errors.Should().Contain(e => e.PropertyName == "Amount" && e.ErrorMessage == PaymentMessages.GatewayAmountTooSmall);
        result.Errors.Should().Contain(e => e.PropertyName == "PaymentMethod" && e.ErrorMessage == PaymentMessages.DebtPaymentMethodInvalid);
    }
}
