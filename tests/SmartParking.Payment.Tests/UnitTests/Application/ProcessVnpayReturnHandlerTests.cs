using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayReturn;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class ProcessVnpayReturnHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IVnpayService> _vnpayServiceMock;
    private readonly ProcessVnpayReturnHandler _handler;

    public ProcessVnpayReturnHandlerTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _vnpayServiceMock = new Mock<IVnpayService>();

        _handler = new ProcessVnpayReturnHandler(
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _vnpayServiceMock.Object,
            NullLogger<ProcessVnpayReturnHandler>.Instance);
    }

    [Fact]
    public async Task Handle_WhenSignatureInvalid_ShouldReturnNull()
    {
        // Arrange
        _vnpayServiceMock.Setup(x => x.ValidateCallback(It.IsAny<IDictionary<string, string>>()))
            .Returns(new VnpayCallbackResult(
                IsSuccess: false,
                IsValidSignature: false,
                TransactionReference: "TXN_INVALID",
                VnpayTransactionNo: null,
                Amount: 0,
                BankCode: null,
                BankTranNo: null,
                CardType: null,
                ResponseCode: null,
                TransactionStatus: null,
                PayDate: null,
                ErrorMessage: "Bad signature"));

        // Act
        var result = await _handler.Handle(new ProcessVnpayReturnCommand(new Dictionary<string, string>()), CancellationToken.None);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task Handle_WhenValidAndPending_ShouldUpdateStatusAndReturnDto()
    {
        // Arrange
        var transaction = PaymentTransaction.Create("TXN_RETURN_SUCCESS", 50000m, "Test");

        _vnpayServiceMock.Setup(x => x.ValidateCallback(It.IsAny<IDictionary<string, string>>()))
            .Returns(new VnpayCallbackResult(
                IsSuccess: true,
                IsValidSignature: true,
                TransactionReference: "TXN_RETURN_SUCCESS",
                VnpayTransactionNo: "12345",
                Amount: 50000m,
                BankCode: "NCB",
                BankTranNo: "B001",
                CardType: "ATM",
                ResponseCode: "00",
                TransactionStatus: "00",
                PayDate: DateTime.UtcNow,
                ErrorMessage: null));

        _paymentRepoMock.Setup(x => x.GetByReferenceAsync("TXN_RETURN_SUCCESS", It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        // Act
        var result = await _handler.Handle(new ProcessVnpayReturnCommand(new Dictionary<string, string>()), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.Status.Should().Be(PaymentStatus.Completed);
        result.VnpayTransactionNo.Should().Be("12345");

        _paymentRepoMock.Verify(x => x.Update(transaction), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}

