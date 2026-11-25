using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayIpn;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Tests.UnitTests.TestDoubles;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class ProcessVnpayIpnHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IVnpayService> _vnpayServiceMock;
    private readonly ProcessVnpayIpnHandler _handler;

    public ProcessVnpayIpnHandlerTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _vnpayServiceMock = new Mock<IVnpayService>();

        _handler = new ProcessVnpayIpnHandler(
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _vnpayServiceMock.Object,
            CompletionServiceFactory.Create(_paymentRepoMock, _unitOfWorkMock),
            NullLogger<ProcessVnpayIpnHandler>.Instance);
    }

    [Fact]
    public async Task Handle_WhenSignatureIsInvalid_ShouldReturnCode97()
    {
        // Arrange
        var command = new ProcessVnpayIpnCommand(new Dictionary<string, string> { ["vnp_TxnRef"] = "TXN_001" });

        _vnpayServiceMock.Setup(x => x.ValidateCallback(It.IsAny<IDictionary<string, string>>()))
            .Returns(new VnpayCallbackResult(
                IsSuccess: false,
                IsValidSignature: false,
                TransactionReference: "TXN_001",
                VnpayTransactionNo: null,
                Amount: 50000m,
                BankCode: null,
                BankTranNo: null,
                CardType: null,
                ResponseCode: null,
                TransactionStatus: null,
                PayDate: null,
                ErrorMessage: "Bad hash"));

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.RspCode.Should().Be("97");
        result.Message.Should().Be("Invalid Checksum");
    }

    [Fact]
    public async Task Handle_WhenOrderNotFound_ShouldReturnCode01()
    {
        // Arrange
        var command = new ProcessVnpayIpnCommand(new Dictionary<string, string> { ["vnp_TxnRef"] = "TXN_NOT_FOUND" });

        _vnpayServiceMock.Setup(x => x.ValidateCallback(It.IsAny<IDictionary<string, string>>()))
            .Returns(new VnpayCallbackResult(
                IsSuccess: true,
                IsValidSignature: true,
                TransactionReference: "TXN_NOT_FOUND",
                VnpayTransactionNo: "123",
                Amount: 50000m,
                BankCode: "NCB",
                BankTranNo: "B123",
                CardType: "ATM",
                ResponseCode: "00",
                TransactionStatus: "00",
                PayDate: DateTime.UtcNow,
                ErrorMessage: null));

        _paymentRepoMock.Setup(x => x.GetByReferenceAsync("TXN_NOT_FOUND", It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransaction?)null);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        result.RspCode.Should().Be("01");
        result.Message.Should().Be("Order Not Found");
    }

    [Fact]
    public async Task Handle_WhenAmountDoesNotMatch_ShouldReturnCode04()
    {
        // Arrange
        var transaction = PaymentTransaction.Create("TXN_AMOUNT_MISMATCH", 50000m, "Test");

        _vnpayServiceMock.Setup(x => x.ValidateCallback(It.IsAny<IDictionary<string, string>>()))
            .Returns(new VnpayCallbackResult(
                IsSuccess: true,
                IsValidSignature: true,
                TransactionReference: "TXN_AMOUNT_MISMATCH",
                VnpayTransactionNo: "123",
                Amount: 70000m, // Received 70k, expected 50k
                BankCode: "NCB",
                BankTranNo: "B123",
                CardType: "ATM",
                ResponseCode: "00",
                TransactionStatus: "00",
                PayDate: DateTime.UtcNow,
                ErrorMessage: null));

        _paymentRepoMock.Setup(x => x.GetByReferenceAsync("TXN_AMOUNT_MISMATCH", It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        // Act
        var result = await _handler.Handle(new ProcessVnpayIpnCommand(new Dictionary<string, string>()), CancellationToken.None);

        // Assert
        result.RspCode.Should().Be("04");
        result.Message.Should().Be("Invalid Amount");
    }

    [Fact]
    public async Task Handle_WhenOrderAlreadyConfirmed_ShouldReturnCode02()
    {
        // Arrange
        var transaction = PaymentTransaction.Create("TXN_ALREADY_DONE", 50000m, "Test");
        transaction.MarkAsCompleted("123", "NCB", "B123", "ATM", "00", DateTime.UtcNow);

        _vnpayServiceMock.Setup(x => x.ValidateCallback(It.IsAny<IDictionary<string, string>>()))
            .Returns(new VnpayCallbackResult(
                IsSuccess: true,
                IsValidSignature: true,
                TransactionReference: "TXN_ALREADY_DONE",
                VnpayTransactionNo: "123",
                Amount: 50000m,
                BankCode: "NCB",
                BankTranNo: "B123",
                CardType: "ATM",
                ResponseCode: "00",
                TransactionStatus: "00",
                PayDate: DateTime.UtcNow,
                ErrorMessage: null));

        _paymentRepoMock.Setup(x => x.GetByReferenceAsync("TXN_ALREADY_DONE", It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        // Act
        var result = await _handler.Handle(new ProcessVnpayIpnCommand(new Dictionary<string, string>()), CancellationToken.None);

        // Assert
        result.RspCode.Should().Be("02");
        result.Message.Should().Be("Order already confirmed");
    }

    [Fact]
    public async Task Handle_WhenValidSuccessIpn_ShouldCompleteTransactionAndReturnCode00()
    {
        // Arrange
        var transaction = PaymentTransaction.Create("TXN_SUCCESS", 50000m, "Test");

        _vnpayServiceMock.Setup(x => x.ValidateCallback(It.IsAny<IDictionary<string, string>>()))
            .Returns(new VnpayCallbackResult(
                IsSuccess: true,
                IsValidSignature: true,
                TransactionReference: "TXN_SUCCESS",
                VnpayTransactionNo: "VNP1456",
                Amount: 50000m,
                BankCode: "NCB",
                BankTranNo: "B999",
                CardType: "ATM",
                ResponseCode: "00",
                TransactionStatus: "00",
                PayDate: DateTime.UtcNow,
                ErrorMessage: null));

        _paymentRepoMock.Setup(x => x.GetByReferenceAsync("TXN_SUCCESS", It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        // Act
        var result = await _handler.Handle(new ProcessVnpayIpnCommand(new Dictionary<string, string>()), CancellationToken.None);

        // Assert
        result.RspCode.Should().Be("00");
        result.Message.Should().Be("Confirm Success");
        transaction.Status.Should().Be(PaymentStatus.Completed);
        transaction.VnpayTransactionNo.Should().Be("VNP1456");

        _paymentRepoMock.Verify(x => x.Update(transaction), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}

