using FluentAssertions;
using Moq;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.CreateVnpayPaymentUrl;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Infrastructure.Services;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class CreateVnpayPaymentUrlHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IBookingServiceGateway> _bookingGatewayMock = new();
    private readonly Mock<IVnpayService> _vnpayServiceMock;
    private readonly CreateVnpayPaymentUrlHandler _handler;

    public CreateVnpayPaymentUrlHandlerTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _vnpayServiceMock = new Mock<IVnpayService>();

        _handler = new CreateVnpayPaymentUrlHandler(
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _vnpayServiceMock.Object,
            new Mock<IWalletRepository>().Object,
            _bookingGatewayMock.Object);
    }

    [Fact]
    public async Task Handle_WithValidCommand_ShouldSaveTransactionAndReturnUrl()
    {
        // Arrange
        var bookingId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        _bookingGatewayMock.Setup(g => g.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(bookingId, "BK-1", userId, Guid.NewGuid(), Guid.NewGuid(), "A-01", "51F-12345",
                "Pending", 45000m, false, DateTime.UtcNow.AddMinutes(10)));
        var command = new CreateVnpayPaymentUrlCommand(
            Amount: 45000m,
            OrderInfo: "Parking check-out fee",
            PaymentType: PaymentType.BookingDeposit,
            OrderReferenceId: bookingId.ToString(),
            UserId: userId,
            IpAddress: "127.0.0.1");

        _vnpayServiceMock.Setup(x => x.CreatePaymentUrl(It.IsAny<VnpayPaymentRequest>()))
            .Returns("https://sandbox.vnpayment.vn/test-payment-url");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.PaymentId.Should().NotBeEmpty();
        result.TransactionReference.Should().NotBeNullOrWhiteSpace();
        result.PaymentUrl.Should().Be("https://sandbox.vnpayment.vn/test-payment-url");
        result.Amount.Should().Be(45000m);

        _paymentRepoMock.Verify(x => x.AddAsync(It.Is<PaymentTransaction>(t =>
            t.Amount == 45000m &&
            t.Status == PaymentStatus.Pending &&
            t.OrderReferenceId == command.OrderReferenceId), It.IsAny<CancellationToken>()), Times.Once);

        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_SessionFee_ShouldThrowBadRequest_AndNotSaveTransaction()
    {
        // A driver-chosen amount for a session fee must never become a payment link (BK-02).
        var command = new CreateVnpayPaymentUrlCommand(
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
        var validator = new CreateVnpayPaymentUrlValidator(new ReturnUrlPolicy(new[] { "http://localhost:5173" }));
        var command = new CreateVnpayPaymentUrlCommand(
            Amount: 0,
            OrderInfo: "Valid info");

        // Act
        var result = validator.Validate(command);

        // Assert
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateVnpayPaymentUrlCommand.Amount));
    }
}

