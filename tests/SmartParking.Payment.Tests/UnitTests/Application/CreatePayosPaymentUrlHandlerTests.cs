using FluentAssertions;
using Moq;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.CreatePayosPaymentUrl;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class CreatePayosPaymentUrlHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IBookingServiceGateway> _bookingGatewayMock = new();
    private readonly Mock<IPayosService> _payosServiceMock;
    private readonly CreatePayosPaymentUrlHandler _handler;

    public CreatePayosPaymentUrlHandlerTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _payosServiceMock = new Mock<IPayosService>();

        _handler = new CreatePayosPaymentUrlHandler(
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _payosServiceMock.Object,
            new Mock<IWalletRepository>().Object,
            _bookingGatewayMock.Object);
    }

    [Fact]
    public async Task Handle_WithValidCommand_ShouldSaveTransactionAndReturnPayosLink()
    {
        // Arrange
        var bookingId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        _bookingGatewayMock.Setup(g => g.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(bookingId, "BK-1", userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345",
                "Pending", 50000m, false, DateTime.UtcNow.AddMinutes(10)));
        var command = new CreatePayosPaymentUrlCommand(
            Amount: 50000m,
            OrderInfo: "Thanh toan giu cho",
            PaymentType: PaymentType.BookingDeposit,
            OrderReferenceId: bookingId.ToString(),
            UserId: userId,
            ReturnUrl: "http://localhost:5173/payment/payos-return",
            CancelUrl: "http://localhost:5173/payment/payos-return?cancel=true");

        var expectedResult = new CreatePayosLinkResult(
            Bin: "970415",
            AccountNumber: "1234567890",
            AccountName: "SMART PARKING CO",
            Amount: 50000,
            Description: "Thanh toan giu cho",
            OrderCode: 123456789012,
            Currency: "VND",
            PaymentLinkId: "link_test_123",
            Status: "PENDING",
            CheckoutUrl: "https://pay.payos.vn/web/test1234",
            QrCode: "00020101021238540010A00000072701240006970415011012345678900208QRIBFTTA53037045405500005802VN62220818Thanh toan giu cho6304");

        _payosServiceMock.Setup(x => x.CreatePaymentLinkAsync(It.IsAny<CreatePayosLinkRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedResult);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.PaymentId.Should().NotBeEmpty();
        result.OrderCode.Should().BeGreaterThan(0);
        result.TransactionReference.Should().Be(result.OrderCode.ToString());
        result.PaymentUrl.Should().Be("https://pay.payos.vn/web/test1234");
        result.QrCode.Should().StartWith("000201");
        result.Amount.Should().Be(50000m);
        result.PaymentLinkId.Should().Be("link_test_123");

        _paymentRepoMock.Verify(x => x.AddAsync(It.Is<PaymentTransaction>(t =>
            t.Amount == 50000m &&
            t.PaymentMethod == PaymentMethod.PayOs &&
            t.Status == PaymentStatus.Pending &&
            t.OrderReferenceId == command.OrderReferenceId), It.IsAny<CancellationToken>()), Times.Once);

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_SessionFee_ShouldThrowBadRequest_AndNotSaveTransaction()
    {
        // A driver-chosen amount for a session fee must never become a payment link (BK-02).
        var command = new CreatePayosPaymentUrlCommand(
            Amount: 5000m,
            OrderInfo: "Phi gui xe",
            PaymentType: PaymentType.SessionFee,
            OrderReferenceId: Guid.NewGuid().ToString(),
            UserId: Guid.NewGuid());

        var act = () => _handler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>();
        _paymentRepoMock.Verify(x => x.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Validator_WithInvalidAmount_ShouldHaveValidationError()
    {
        // Arrange
        var validator = new CreatePayosPaymentUrlValidator(new ReturnUrlPolicy(new[] { "http://localhost:5173" }));
        var command = new CreatePayosPaymentUrlCommand(
            Amount: -1000m,
            OrderInfo: "Invalid amount");

        // Act
        var result = validator.Validate(command);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreatePayosPaymentUrlCommand.Amount));
    }
}

