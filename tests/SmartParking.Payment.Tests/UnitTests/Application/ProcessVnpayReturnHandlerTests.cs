using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Payments.Commands.ProcessVnpayReturn;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using SmartParking.Payment.Tests.UnitTests.TestDoubles;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class ProcessVnpayReturnHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock;
    private readonly Mock<IUnitOfWork> _unitOfWorkMock;
    private readonly Mock<IVnpayService> _vnpayServiceMock;
    private readonly Mock<IWalletRepository> _walletRepoMock;
    private readonly ProcessVnpayReturnHandler _handler;

    public ProcessVnpayReturnHandlerTests()
    {
        _paymentRepoMock = new Mock<IPaymentRepository>();
        _unitOfWorkMock = new Mock<IUnitOfWork>();
        _vnpayServiceMock = new Mock<IVnpayService>();
        _walletRepoMock = new Mock<IWalletRepository>();

        _handler = new ProcessVnpayReturnHandler(
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _vnpayServiceMock.Object,
            CompletionServiceFactory.Create(_paymentRepoMock, _unitOfWorkMock, _walletRepoMock),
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
        result.TransactionReference.Should().Be("TXN_RETURN_SUCCESS");

        _paymentRepoMock.Verify(x => x.Update(transaction), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenWalletTopupAndSuccess_ShouldCreditWalletAndAddWalletTransaction()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, 100000m);
        var transaction = PaymentTransaction.Create(
            transactionReference: "TXN_TOPUP_RETURN",
            amount: 50000m,
            orderInfo: "Nạp tiền ví",
            paymentMethod: PaymentMethod.Vnpay,
            paymentType: PaymentType.WalletTopup,
            userId: userId);

        _vnpayServiceMock.Setup(x => x.ValidateCallback(It.IsAny<IDictionary<string, string>>()))
            .Returns(new VnpayCallbackResult(
                IsSuccess: true,
                IsValidSignature: true,
                TransactionReference: "TXN_TOPUP_RETURN",
                VnpayTransactionNo: "VNP123",
                Amount: 50000m,
                BankCode: "NCB",
                BankTranNo: "B001",
                CardType: "ATM",
                ResponseCode: "00",
                TransactionStatus: "00",
                PayDate: DateTime.UtcNow,
                ErrorMessage: null));

        _paymentRepoMock.Setup(x => x.GetByReferenceAsync("TXN_TOPUP_RETURN", It.IsAny<CancellationToken>()))
            .ReturnsAsync(transaction);

        _walletRepoMock.Setup(x => x.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        // Act
        var result = await _handler.Handle(new ProcessVnpayReturnCommand(new Dictionary<string, string>()), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result!.Status.Should().Be(PaymentStatus.Completed);
        wallet.Balance.Should().Be(150000m);

        _walletRepoMock.Verify(x => x.UpdateAsync(wallet, It.IsAny<CancellationToken>()), Times.Once);
        _walletRepoMock.Verify(x => x.AddTransactionAsync(It.Is<WalletTransaction>(tx =>
            tx.TransactionType == WalletTransactionType.Topup &&
            tx.Amount == 50000m &&
            tx.BalanceAfter == 150000m), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
