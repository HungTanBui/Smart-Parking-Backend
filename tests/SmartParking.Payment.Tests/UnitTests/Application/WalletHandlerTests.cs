using FluentAssertions;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Models;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Application.Features.Wallet.Commands.ChangeWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.ForgotWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.ResetWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.SetWalletPin;
using SmartParking.Payment.Application.Features.Wallet.Commands.ToggleWalletLock;
using SmartParking.Payment.Application.Features.Wallet.Commands.TopupWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.TransferWallet;
using SmartParking.Payment.Application.Features.Wallet.Commands.UpdateWalletSettings;
using SmartParking.Payment.Application.Features.Wallet.Commands.WithdrawWallet;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletByUserId;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletQr;
using SmartParking.Payment.Application.Features.Wallet.Queries.GetWalletTransactions;
using SmartParking.Payment.Application.Features.Wallet.Queries.LookupWalletRecipient;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class WalletHandlerTests
{
    private readonly Mock<IWalletRepository> _walletRepoMock = new();
    private readonly Mock<IPaymentRepository> _paymentRepoMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IVnpayService> _vnpayServiceMock = new();
    private readonly Mock<IPayosService> _payosServiceMock = new();
    private readonly Mock<IBookingServiceGateway> _bookingGatewayMock = new();
    private readonly Mock<IPinHasher> _pinHasherMock = new();
    private readonly Mock<IWalletOtpService> _walletOtpServiceMock = new();
    private readonly Mock<IWalletEmailService> _walletEmailServiceMock = new();
    private readonly Mock<IWalletSmsService> _walletSmsServiceMock = new();
    private readonly Mock<IUserContactGateway> _userContactGatewayMock = new();
    private readonly Mock<IWalletQrService> _walletQrServiceMock = new();

    // -------------------------------------------------------------
    // 1. GetWalletByUserIdHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task GetWalletByUserId_WhenWalletExists_ShouldReturnWalletDto()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(150000m);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new GetWalletByUserIdHandler(_walletRepoMock.Object, _unitOfWorkMock.Object);

        // Act
        var result = await handler.Handle(new GetWalletByUserIdQuery(userId), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().Be(wallet.Id);
        result.Balance.Should().Be(150000m);
        result.Status.Should().Be(WalletStatus.Active.ToString());
    }

    [Fact]
    public async Task GetWalletByUserId_WhenWalletDoesNotExist_ShouldCreateNewWalletAndSave()
    {
        // Arrange
        var userId = Guid.NewGuid();

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Wallet?)null);

        var handler = new GetWalletByUserIdHandler(_walletRepoMock.Object, _unitOfWorkMock.Object);

        // Act
        var result = await handler.Handle(new GetWalletByUserIdQuery(userId), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Id.Should().NotBeEmpty();
        result.Balance.Should().Be(0m);
        _walletRepoMock.Verify(r => r.AddAsync(It.Is<Wallet>(w => w.UserId == userId), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // -------------------------------------------------------------
    // 2. GetWalletTransactionsHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task GetWalletTransactions_WhenWalletExists_ShouldReturnTransactions()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        var txns = new List<WalletTransaction>
        {
            WalletTransaction.CreateTopup(wallet.Id, userId, 100000m, 0m, "Topup"),
            WalletTransaction.CreatePayment(wallet.Id, userId, 30000m, 100000m, "Payment")
        };

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _walletRepoMock.Setup(r => r.GetTransactionsByWalletIdAsync(wallet.Id, 1, 20, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(txns);
        _walletRepoMock.Setup(r => r.CountTransactionsByWalletIdAsync(wallet.Id, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(2);

        var handler = new GetWalletTransactionsHandler(_walletRepoMock.Object, _unitOfWorkMock.Object);

        // Act
        var result = await handler.Handle(new GetWalletTransactionsQuery(userId), CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.TotalCount.Should().Be(2);
        result.Items.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetWalletTransactions_WhenPaymentRepositoryProvided_ShouldPopulatePaymentIds()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        var bookingId = Guid.NewGuid();
        var topupRef = "PAYOS_TOPUP_123";

        var txns = new List<WalletTransaction>
        {
            WalletTransaction.CreateTopup(wallet.Id, userId, 100000m, 0m, "Topup", topupRef),
            WalletTransaction.CreatePayment(wallet.Id, userId, 30000m, 100000m, "Pay booking", bookingId.ToString())
        };

        var topupPayment = PaymentTransaction.Create(topupRef, 100000m, "Nap vi", PaymentMethod.PayOs, PaymentType.WalletTopup, null, userId);
        var bookingPayment = PaymentTransaction.Create("PAY_RES_1", 30000m, "Giu cho", PaymentMethod.Wallet, PaymentType.BookingDeposit, bookingId.ToString(), userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        _walletRepoMock.Setup(r => r.GetTransactionsByWalletIdAsync(wallet.Id, 1, 20, null, It.IsAny<CancellationToken>())).ReturnsAsync(txns);
        _walletRepoMock.Setup(r => r.CountTransactionsByWalletIdAsync(wallet.Id, null, It.IsAny<CancellationToken>())).ReturnsAsync(2);
        _paymentRepoMock.Setup(r => r.GetByUserIdAndReferencesAsync(userId, It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { topupPayment, bookingPayment });

        var handler = new GetWalletTransactionsHandler(_walletRepoMock.Object, _unitOfWorkMock.Object, _paymentRepoMock.Object);

        var result = await handler.Handle(new GetWalletTransactionsQuery(userId), CancellationToken.None);

        result.Items[0].PaymentId.Should().Be(topupPayment.Id);
        result.Items[1].PaymentId.Should().Be(bookingPayment.Id);
    }

    // -------------------------------------------------------------
    // 3. TopupWalletCommandHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task TopupWallet_WithDirectMethod_ShouldCreditWalletDirectly()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new TopupWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _vnpayServiceMock.Object,
            _payosServiceMock.Object,
            NullLogger<TopupWalletCommandHandler>.Instance);

        var command = new TopupWalletCommand(userId, 50000m, "Direct", IsAdmin: true);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.CurrentBalance.Should().Be(50000m);
        wallet.Balance.Should().Be(50000m);
        _walletRepoMock.Verify(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TopupWallet_WithVnpayMethod_ShouldGeneratePaymentUrl()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _vnpayServiceMock.Setup(v => v.CreatePaymentUrl(It.IsAny<VnpayPaymentRequest>()))
            .Returns("https://sandbox.vnpayment.vn/paymentv2/vpcpay.html?token=123");

        var handler = new TopupWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _vnpayServiceMock.Object,
            _payosServiceMock.Object,
            NullLogger<TopupWalletCommandHandler>.Instance);

        var command = new TopupWalletCommand(userId, 100000m, "Vnpay", "Nạp tiền ví", "http://return.url", IpAddress: "127.0.0.1");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.PaymentUrl.Should().Contain("vnpayment.vn");
        _paymentRepoMock.Verify(p => p.AddAsync(It.Is<PaymentTransaction>(t => t.PaymentType == PaymentType.WalletTopup), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TopupWallet_WhenWalletIsLocked_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Lock();

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new TopupWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _vnpayServiceMock.Object,
            _payosServiceMock.Object,
            NullLogger<TopupWalletCommandHandler>.Instance);

        var command = new TopupWalletCommand(userId, 50000m, "Direct", IsAdmin: true);

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>();
    }

    // -------------------------------------------------------------
    // 4. WithdrawWalletCommandHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task WithdrawWallet_WithSufficientBalanceAndValidPin_ShouldSucceed()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(200000m);
        wallet.SetPin("$2a$11$hashedPin");

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _pinHasherMock.Setup(p => p.VerifyPin("123456", wallet.PinHash!))
            .Returns(true);

        var handler = new WithdrawWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<WithdrawWalletCommandHandler>.Instance);

        var command = new WithdrawWalletCommand(userId, 100000m, "Vietcombank", "123456789", "NGUYEN VAN A", "123456", "Rút tiền về tài khoản");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.RemainingBalance.Should().Be(100000m);
        result.Status.Should().Be(WalletTransactionStatus.Completed.ToString());
        wallet.Balance.Should().Be(100000m);
        _walletRepoMock.Verify(r => r.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WithdrawWallet_WhenPinNotSet_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(200000m);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new WithdrawWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<WithdrawWalletCommandHandler>.Instance);

        var command = new WithdrawWalletCommand(userId, 100000m, "Vietcombank", "123456789", "NGUYEN VAN A", "123456");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Ví chưa thiết lập mã PIN*");
    }

    [Fact]
    public async Task WithdrawWallet_WhenPinInvalid_ShouldRecordFailedAttemptAndThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(200000m);
        wallet.SetPin("$2a$11$hashedPin");

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _pinHasherMock.Setup(p => p.VerifyPin("wrongPin", wallet.PinHash!))
            .Returns(false);

        var handler = new WithdrawWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<WithdrawWalletCommandHandler>.Instance);

        var command = new WithdrawWalletCommand(userId, 100000m, "Vietcombank", "123456789", "NGUYEN VAN A", "wrongPin");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Mã PIN không chính xác*");
        wallet.FailedPinAttempts.Should().Be(1);
        _walletRepoMock.Verify(r => r.UpdateAsync(wallet, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WithdrawWallet_WithInsufficientBalance_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(60000m);
        wallet.SetPin("$2a$11$hashedPin");

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _pinHasherMock.Setup(p => p.VerifyPin("123456", wallet.PinHash!))
            .Returns(true);

        var handler = new WithdrawWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<WithdrawWalletCommandHandler>.Instance);

        var command = new WithdrawWalletCommand(userId, 100000m, "Vietcombank", "123456789", "NGUYEN VAN A", "123456");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Số dư ví không đủ*");
    }

    // -------------------------------------------------------------
    // 5. PayBookingWithWalletCommandHandler
    // -------------------------------------------------------------
    /// <summary>Checks that a verified PIN allows the reservation debit and confirmation.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WithValidBookingAndBalance_ShouldDeductBalanceAndConfirmBooking()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.SetPin("test-hash");
        _pinHasherMock.Setup(h => h.VerifyPin("012345", "test-hash")).Returns(true);
        wallet.Deposit(100000m);

        var bookingInfo = new BookingDetails(
            Id: bookingId,
            Code: "BK-12345",
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "A-01",
            PlateNumber: "51F-12345",
            Status: "Pending",
            TotalAmount: 50000m,
            IsHoldExpired: false,
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(10));

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookingInfo);
        _bookingGatewayMock.Setup(b => b.ConfirmBookingAsync(bookingId, It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var senderMock = new Mock<ISender>();
        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance,
            _pinHasherMock.Object,
            sender: senderMock.Object);

        var command = new PayBookingWithWalletCommand(userId, bookingId, Pin: "012345", Note: "Thanh toan giu cho");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.BookingId.Should().Be(bookingId);
        result.AmountPaid.Should().Be(50000m);
        result.RemainingBalance.Should().Be(50000m);
        wallet.Balance.Should().Be(50000m);

        _bookingGatewayMock.Verify(b => b.ConfirmBookingAsync(bookingId, It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Once);
        _paymentRepoMock.Verify(p => p.AddAsync(It.Is<PaymentTransaction>(t => t.PaymentMethod == PaymentMethod.Wallet && t.Status == PaymentStatus.Completed), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        senderMock.Verify(s => s.Send(It.Is<CreateReceiptCommand>(c => c.PaymentId == result.PaymentId && c.LicensePlate == "51F-12345"), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>Rejects a payment for a missing reservation.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WhenReservationNotFound_ShouldThrowNotFoundException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(100000m);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BookingDetails?)null);

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance, _pinHasherMock.Object);

        var command = new PayBookingWithWalletCommand(userId, bookingId);

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>();
    }

    /// <summary>Rejects payment for another user’s reservation.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WhenUserNotOwner_ShouldThrowForbiddenException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var anotherUserId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(100000m);

        var bookingInfo = new BookingDetails(
            Id: bookingId,
            Code: "BK-12345",
            UserId: anotherUserId, // Different user
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "A-01",
            PlateNumber: "51F-12345",
            Status: "Pending",
            TotalAmount: 50000m,
            IsHoldExpired: false,
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(10));

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookingInfo);

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance, _pinHasherMock.Object);

        var command = new PayBookingWithWalletCommand(userId, bookingId);

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>()
            .WithMessage("*không có quyền*");
    }

    /// <summary>Rejects payment after the reservation hold expires.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WhenHoldExpired_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(100000m);

        var bookingInfo = new BookingDetails(
            Id: bookingId,
            Code: "BK-12345",
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "A-01",
            PlateNumber: "51F-12345",
            Status: "Pending",
            TotalAmount: 50000m,
            IsHoldExpired: true, // Expired!
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(-5));

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookingInfo);

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance, _pinHasherMock.Object);

        var command = new PayBookingWithWalletCommand(userId, bookingId);

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*quá hạn*");
    }

    /// <summary>Checks that a valid PIN cannot authorize a debit above the wallet balance.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WhenInsufficientBalance_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.SetPin("test-hash");
        _pinHasherMock.Setup(h => h.VerifyPin("012345", "test-hash")).Returns(true);
        wallet.Deposit(20000m); // only 20,000

        var bookingInfo = new BookingDetails(
            Id: bookingId,
            Code: "BK-12345",
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "A-01",
            PlateNumber: "51F-12345",
            Status: "Pending",
            TotalAmount: 50000m,
            IsHoldExpired: false,
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(10));

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookingInfo);

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance, _pinHasherMock.Object);

        var command = new PayBookingWithWalletCommand(userId, bookingId, Pin: "012345");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Số dư ví không đủ*");
    }

    /// <summary>Checks that rejected booking confirmation refunds the wallet.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WhenBookingConfirmationFails_ShouldRefundWalletAndThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.SetPin("test-hash");
        _pinHasherMock.Setup(h => h.VerifyPin("012345", "test-hash")).Returns(true);
        wallet.Deposit(100000m);

        var bookingInfo = new BookingDetails(
            Id: bookingId,
            Code: "BK-12345",
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "A-01",
            PlateNumber: "51F-12345",
            Status: "Pending",
            TotalAmount: 50000m,
            IsHoldExpired: false,
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(10));

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookingInfo);
        _bookingGatewayMock.Setup(b => b.ConfirmBookingAsync(bookingId, It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance, _pinHasherMock.Object);

        var command = new PayBookingWithWalletCommand(userId, bookingId, Pin: "012345", Note: "Thanh toan giu cho");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*hoàn trả về ví*");
        wallet.Balance.Should().Be(100000m);
        _walletRepoMock.Verify(r => r.AddTransactionAsync(
            It.Is<WalletTransaction>(t => t.TransactionType == WalletTransactionType.Refund && t.Amount == 50000m),
            It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    // -------------------------------------------------------------
    // 6. SetWalletPinCommandHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task SetWalletPin_WhenValid_ShouldSetPinSuccessfully()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _pinHasherMock.Setup(p => p.HashPin("123456"))
            .Returns("$2a$11$hashedPin");

        var handler = new SetWalletPinCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<SetWalletPinCommandHandler>.Instance);

        var command = new SetWalletPinCommand(userId, "123456", "123456");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().BeTrue();
        wallet.HasPin.Should().BeTrue();
        wallet.PinHash.Should().Be("$2a$11$hashedPin");
        _walletRepoMock.Verify(r => r.UpdateAsync(wallet, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SetWalletPin_WhenPinAlreadySet_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.SetPin("$2a$11$existingPin");

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new SetWalletPinCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<SetWalletPinCommandHandler>.Instance);

        var command = new SetWalletPinCommand(userId, "123456", "123456");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Ví đã có mã PIN*");
    }

    // -------------------------------------------------------------
    // 7. ChangeWalletPinCommandHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task ChangeWalletPin_WhenValid_ShouldUpdatePinSuccessfully()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.SetPin("$2a$11$oldPinHash");

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _pinHasherMock.Setup(p => p.VerifyPin("123456", "$2a$11$oldPinHash"))
            .Returns(true);
        _pinHasherMock.Setup(p => p.HashPin("654321"))
            .Returns("$2a$11$newPinHash");

        var handler = new ChangeWalletPinCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<ChangeWalletPinCommandHandler>.Instance);

        var command = new ChangeWalletPinCommand(userId, "123456", "654321", "654321");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().BeTrue();
        wallet.PinHash.Should().Be("$2a$11$newPinHash");
        wallet.FailedPinAttempts.Should().Be(0);
        _walletRepoMock.Verify(r => r.UpdateAsync(wallet, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ChangeWalletPin_WhenPinNotSet_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new ChangeWalletPinCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<ChangeWalletPinCommandHandler>.Instance);

        var command = new ChangeWalletPinCommand(userId, "123456", "654321", "654321");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Ví chưa thiết lập mã PIN*");
    }

    [Fact]
    public async Task ChangeWalletPin_WhenOldPinIncorrect_ShouldRecordFailedAttemptAndThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.SetPin("$2a$11$oldPinHash");

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _pinHasherMock.Setup(p => p.VerifyPin("wrongPin", "$2a$11$oldPinHash"))
            .Returns(false);

        var handler = new ChangeWalletPinCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<ChangeWalletPinCommandHandler>.Instance);

        var command = new ChangeWalletPinCommand(userId, "wrongPin", "654321", "654321");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Mã PIN cũ không chính xác*");
        wallet.FailedPinAttempts.Should().Be(1);
        _walletRepoMock.Verify(r => r.UpdateAsync(wallet, It.IsAny<CancellationToken>()), Times.Once);
    }

    // -------------------------------------------------------------
    // 8. TransferWalletCommandHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task TransferWallet_WhenValid_ShouldTransferSuccessfully()
    {
        // Arrange
        var senderUserId = Guid.NewGuid();
        var receiverUserId = Guid.NewGuid();

        var senderWallet = Wallet.Create(senderUserId);
        senderWallet.Deposit(200000m);
        senderWallet.SetPin("$2a$11$senderPin");

        var receiverWallet = Wallet.Create(receiverUserId);
        receiverWallet.Deposit(50000m);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(senderUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(senderWallet);
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(receiverUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(receiverWallet);
        _pinHasherMock.Setup(p => p.VerifyPin("123456", senderWallet.PinHash!))
            .Returns(true);

        var handler = new TransferWalletCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<TransferWalletCommandHandler>.Instance);

        var command = new TransferWalletCommand(senderUserId, receiverUserId, 50000m, "123456", "Chuyen tien ca phe");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.ReceiverUserId.Should().Be(receiverUserId);
        result.Amount.Should().Be(50000m);
        result.RemainingBalance.Should().Be(150000m);
        senderWallet.Balance.Should().Be(150000m);
        receiverWallet.Balance.Should().Be(100000m);

        _walletRepoMock.Verify(r => r.AddTransactionAsync(It.Is<WalletTransaction>(t => t.TransactionType == WalletTransactionType.TransferOut), It.IsAny<CancellationToken>()), Times.Once);
        _walletRepoMock.Verify(r => r.AddTransactionAsync(It.Is<WalletTransaction>(t => t.TransactionType == WalletTransactionType.TransferIn), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TransferWallet_ToSelf_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var handler = new TransferWalletCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<TransferWalletCommandHandler>.Instance);

        var command = new TransferWalletCommand(userId, userId, 50000m, "123456");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Không thể tự chuyển tiền cho chính mình*");
    }

    [Fact]
    public async Task TransferWallet_WithInsufficientBalance_ShouldThrowBadRequestException()
    {
        // Arrange
        var senderUserId = Guid.NewGuid();
        var receiverUserId = Guid.NewGuid();

        var senderWallet = Wallet.Create(senderUserId);
        senderWallet.Deposit(30000m);
        senderWallet.SetPin("$2a$11$senderPin");

        var receiverWallet = Wallet.Create(receiverUserId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(senderUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(senderWallet);
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(receiverUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(receiverWallet);
        _pinHasherMock.Setup(p => p.VerifyPin("123456", senderWallet.PinHash!))
            .Returns(true);

        var handler = new TransferWalletCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<TransferWalletCommandHandler>.Instance);

        var command = new TransferWalletCommand(senderUserId, receiverUserId, 50000m, "123456");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Số dư ví không đủ*");
    }

    [Fact]
    public async Task TransferWallet_WhenReceiverWalletLocked_ShouldThrowBadRequestException()
    {
        // Arrange
        var senderUserId = Guid.NewGuid();
        var receiverUserId = Guid.NewGuid();

        var senderWallet = Wallet.Create(senderUserId);
        senderWallet.Deposit(100000m);
        senderWallet.SetPin("$2a$11$senderPin");

        var receiverWallet = Wallet.Create(receiverUserId);
        receiverWallet.Lock();

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(senderUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(senderWallet);
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(receiverUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(receiverWallet);
        _pinHasherMock.Setup(p => p.VerifyPin("123456", senderWallet.PinHash!))
            .Returns(true);

        var handler = new TransferWalletCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<TransferWalletCommandHandler>.Instance);

        var command = new TransferWalletCommand(senderUserId, receiverUserId, 50000m, "123456");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*người nhận đang bị tạm khóa*");
    }

    // -------------------------------------------------------------
    // 9. ForgotWalletPinCommandHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task ForgotWalletPin_ViaEmail_ShouldSendEmailAndReturnMaskedResponse()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new ForgotWalletPinCommandHandler(
            _walletRepoMock.Object,
            _walletOtpServiceMock.Object,
            _walletEmailServiceMock.Object,
            _walletSmsServiceMock.Object,
            _userContactGatewayMock.Object,
            NullLogger<ForgotWalletPinCommandHandler>.Instance);

        _userContactGatewayMock.Setup(g => g.GetUserContactAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(userId, "nguyenvana@gmail.com", "0912345678", "Nguyen Van A"));

        var command = new ForgotWalletPinCommand(userId, "Email");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Channel.Should().Be("Email");
        result.SentTo.Should().Be("n***a@gmail.com");
        result.ExpiresInSeconds.Should().Be(600);

        _walletOtpServiceMock.Verify(s => s.SaveOtpAsync(userId, It.IsAny<string>(), TimeSpan.FromMinutes(10), It.IsAny<CancellationToken>()), Times.Once);
        _walletEmailServiceMock.Verify(s => s.SendPinResetOtpEmailAsync("nguyenvana@gmail.com", "Nguyen Van A", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ForgotWalletPin_ViaSms_ShouldSendSmsAndReturnMaskedResponse()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new ForgotWalletPinCommandHandler(
            _walletRepoMock.Object,
            _walletOtpServiceMock.Object,
            _walletEmailServiceMock.Object,
            _walletSmsServiceMock.Object,
            _userContactGatewayMock.Object,
            NullLogger<ForgotWalletPinCommandHandler>.Instance);

        _userContactGatewayMock.Setup(g => g.GetUserContactAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(userId, "nguyenvana@gmail.com", "0912345678", "Nguyen Van A"));

        var command = new ForgotWalletPinCommand(userId, "Sms");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.Channel.Should().Be("Sms");
        result.SentTo.Should().Be("09****5678");

        _walletOtpServiceMock.Verify(s => s.SaveOtpAsync(userId, It.IsAny<string>(), TimeSpan.FromMinutes(10), It.IsAny<CancellationToken>()), Times.Once);
        _walletSmsServiceMock.Verify(s => s.SendPinResetOtpSmsAsync("0912345678", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ForgotWalletPin_WhenChannelInvalid_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new ForgotWalletPinCommandHandler(
            _walletRepoMock.Object,
            _walletOtpServiceMock.Object,
            _walletEmailServiceMock.Object,
            _walletSmsServiceMock.Object,
            _userContactGatewayMock.Object,
            NullLogger<ForgotWalletPinCommandHandler>.Instance);

        var command = new ForgotWalletPinCommand(userId, "Telegram");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Kênh gửi OTP không được hỗ trợ*");
    }

    [Fact]
    public async Task ForgotWalletPin_WhenNoContactInfo_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _userContactGatewayMock.Setup(g => g.GetUserContactAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserContactInfo?)null);

        var handler = new ForgotWalletPinCommandHandler(
            _walletRepoMock.Object,
            _walletOtpServiceMock.Object,
            _walletEmailServiceMock.Object,
            _walletSmsServiceMock.Object,
            _userContactGatewayMock.Object,
            NullLogger<ForgotWalletPinCommandHandler>.Instance);

        var command = new ForgotWalletPinCommand(userId, "Email");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Không tìm thấy thông tin Email hoặc Số điện thoại*");
    }

    // -------------------------------------------------------------
    // 10. ResetWalletPinCommandHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task ResetWalletPin_WithValidOtp_ShouldUpdatePinAndUnlockWallet()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Lock();

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _walletOtpServiceMock.Setup(s => s.ValidateAndConsumeOtpAsync(userId, "123456", It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _pinHasherMock.Setup(p => p.HashPin("654321"))
            .Returns("$2a$11$newPinHash");

        var handler = new ResetWalletPinCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _walletOtpServiceMock.Object,
            _pinHasherMock.Object,
            NullLogger<ResetWalletPinCommandHandler>.Instance);

        var command = new ResetWalletPinCommand(userId, "123456", "654321", "654321");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().BeTrue();
        wallet.PinHash.Should().Be("$2a$11$newPinHash");
        wallet.Status.Should().Be(WalletStatus.Active);
        wallet.FailedPinAttempts.Should().Be(0);

        _walletRepoMock.Verify(r => r.UpdateAsync(wallet, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ResetWalletPin_WithInvalidOtp_ShouldThrowBadRequestExceptionWithRemainingAttempts()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _walletOtpServiceMock.Setup(s => s.ValidateAndConsumeOtpAsync(userId, "wrongOtp", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _walletOtpServiceMock.Setup(s => s.GetRemainingAttemptsAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(3);

        var handler = new ResetWalletPinCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _walletOtpServiceMock.Object,
            _pinHasherMock.Object,
            NullLogger<ResetWalletPinCommandHandler>.Instance);

        var command = new ResetWalletPinCommand(userId, "wrongOtp", "654321", "654321");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Mã OTP không chính xác. Bạn còn 3 lần thử.*");
    }

    [Fact]
    public async Task ResetWalletPin_WhenOtpExpired_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _walletOtpServiceMock.Setup(s => s.ValidateAndConsumeOtpAsync(userId, "999999", It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _walletOtpServiceMock.Setup(s => s.GetRemainingAttemptsAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);

        var handler = new ResetWalletPinCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _walletOtpServiceMock.Object,
            _pinHasherMock.Object,
            NullLogger<ResetWalletPinCommandHandler>.Instance);

        var command = new ResetWalletPinCommand(userId, "999999", "654321", "654321");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Mã OTP không tồn tại hoặc đã hết hạn*");
    }

    // -------------------------------------------------------------
    // 8. UpdateWalletSettingsCommandHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task UpdateWalletSettings_WithValidLimits_ShouldUpdateAndReturnWalletDto()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _walletRepoMock.Setup(r => r.GetDailySpentAmountAsync(wallet.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(50000m);

        var handler = new UpdateWalletSettingsCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<UpdateWalletSettingsCommandHandler>.Instance);

        var command = new UpdateWalletSettingsCommand(userId, 30000m, 500000m, 2000000m);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.LowBalanceAlertThreshold.Should().Be(30000m);
        result.PinFreePaymentLimit.Should().Be(500000m);
        result.DailySpendingLimit.Should().Be(2000000m);
        result.TodaySpent.Should().Be(50000m);

        _walletRepoMock.Verify(r => r.UpdateAsync(wallet, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    // -------------------------------------------------------------
    // 9. ToggleWalletLockCommandHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task ToggleWalletLock_WhenActiveAndNoParam_ShouldLockWallet()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new ToggleWalletLockCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<ToggleWalletLockCommandHandler>.Instance);

        var command = new ToggleWalletLockCommand(userId);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Status.Should().Be("Locked");
        wallet.Status.Should().Be(WalletStatus.Locked);
        _walletRepoMock.Verify(r => r.UpdateAsync(wallet, It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ToggleWalletLock_WhenLockExplicitlyFalse_ShouldUnlockWallet()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Lock();

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);

        var handler = new ToggleWalletLockCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<ToggleWalletLockCommandHandler>.Instance);

        var command = new ToggleWalletLockCommand(userId, Lock: false);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Status.Should().Be("Active");
        wallet.Status.Should().Be(WalletStatus.Active);
    }

    // -------------------------------------------------------------
    // 10. PayBookingWithWalletCommandHandler - Limits & Alerts
    // -------------------------------------------------------------
    /// <summary>Rejects a small payment with a missing or incorrect PIN before debiting the wallet.</summary>
    /// <param name="pin">The missing or incorrect PIN submitted for the payment.</param>
    /// <param name="errorCode">The expected rejection code.</param>
    /// <returns>A task representing the test execution.</returns>
    [Theory]
    [InlineData(null, "PIN_REQUIRED")]
    [InlineData("111111", "INVALID_WALLET_PIN")]
    public async Task PayBookingWithWallet_WhenSmallPaymentHasInvalidPin_ShouldReject(string? pin, string errorCode)
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(2000000m);
        wallet.SetPin("$2a$11$samplePinHash");
        wallet.UpdateSettings(50000m, 1000000m, 5000000m); // PinFreeLimit = 1,000,000

        var bookingInfo = new BookingDetails(
            Id: bookingId,
            Code: "BK-OVER-LIMIT",
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "VIP-01",
            PlateNumber: "51F-12345",
            Status: "Pending",
            TotalAmount: 10000m,
            IsHoldExpired: false,
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(10));

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookingInfo);

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance,
            _pinHasherMock.Object);

        var command = new PayBookingWithWalletCommand(userId, bookingId, Pin: pin);
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .Where(error => error.ErrorCode == errorCode);
        wallet.Balance.Should().Be(2000000m);
    }

    [Fact]
    public async Task PayBookingWithWallet_WhenAmountExceedsPinFreeLimitAndPinIsCorrect_ShouldSucceed()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(2000000m);
        wallet.SetPin("$2a$11$samplePinHash");
        wallet.UpdateSettings(50000m, 1000000m, 5000000m);

        var bookingInfo = new BookingDetails(
            Id: bookingId,
            Code: "BK-OVER-LIMIT",
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "VIP-01",
            PlateNumber: "51F-12345",
            Status: "Pending",
            TotalAmount: 1500000m,
            IsHoldExpired: false,
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(10));

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookingInfo);
        _bookingGatewayMock.Setup(b => b.ConfirmBookingAsync(bookingId, It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _pinHasherMock.Setup(p => p.VerifyPin("123456", "$2a$11$samplePinHash"))
            .Returns(true);

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance,
            _pinHasherMock.Object);

        var command = new PayBookingWithWalletCommand(userId, bookingId, Pin: "123456");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.AmountPaid.Should().Be(1500000m);
        result.RemainingBalance.Should().Be(500000m);
        wallet.Balance.Should().Be(500000m);
    }

    [Fact]
    public async Task PayBookingWithWallet_WhenDailySpendingLimitExceeded_ShouldThrowBadRequestException()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.Deposit(10000000m);
        wallet.UpdateSettings(50000m, 2000000m, 5000000m); // Daily limit = 5,000,000

        var bookingInfo = new BookingDetails(
            Id: bookingId,
            Code: "BK-DAILY-LIMIT",
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "VIP-01",
            PlateNumber: "51F-12345",
            Status: "Pending",
            TotalAmount: 1500000m,
            IsHoldExpired: false,
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(10));

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _walletRepoMock.Setup(r => r.GetDailySpentAmountAsync(wallet.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(4000000m); // Đã tiêu 4,000,000 + 1,500,000 = 5,500,000 > 5,000,000
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookingInfo);

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance,
            _pinHasherMock.Object);

        var command = new PayBookingWithWalletCommand(userId, bookingId);

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*hạn mức chi tiêu tối đa trong ngày*");
    }

    /// <summary>Returns a low-balance alert after an authorized debit.</summary>
    /// <returns>A task representing the test execution.</returns>
    [Fact]
    public async Task PayBookingWithWallet_WhenBalanceDropsBelowThreshold_ShouldReturnLowBalanceAlert()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);
        wallet.SetPin("test-hash");
        _pinHasherMock.Setup(h => h.VerifyPin("012345", "test-hash")).Returns(true);
        wallet.Deposit(70000m);
        wallet.UpdateSettings(50000m, 1000000m, 5000000m); // Threshold = 50,000

        var bookingInfo = new BookingDetails(
            Id: bookingId,
            Code: "BK-LOW-BAL",
            UserId: userId,
            ParkingLotId: Guid.NewGuid(),
            SlotId: Guid.NewGuid(),
            SlotCode: "A-01",
            PlateNumber: "51F-12345",
            Status: "Pending",
            TotalAmount: 30000m, // 70,000 - 30,000 = 40,000 < 50,000
            IsHoldExpired: false,
            HoldExpiresAt: DateTime.UtcNow.AddMinutes(10));

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _walletRepoMock.Setup(r => r.GetDailySpentAmountAsync(wallet.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0m);
        _bookingGatewayMock.Setup(b => b.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(bookingInfo);
        _bookingGatewayMock.Setup(b => b.ConfirmBookingAsync(bookingId, It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var handler = new PayBookingWithWalletCommandHandler(
            _walletRepoMock.Object,
            _paymentRepoMock.Object,
            _bookingGatewayMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance,
            _pinHasherMock.Object);

        var command = new PayBookingWithWalletCommand(userId, bookingId, Pin: "012345");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.RemainingBalance.Should().Be(40000m);
        result.IsLowBalance.Should().BeTrue();
        result.LowBalanceAlert.Should().NotBeNull();
        result.LowBalanceAlert.Should().Contain("40,000 VND");
    }

    // -------------------------------------------------------------
    // 11. TransferWalletCommandHandler - Limits & Alerts
    // -------------------------------------------------------------
    [Fact]
    public async Task TransferWallet_WhenDailySpendingLimitExceeded_ShouldThrowBadRequestException()
    {
        // Arrange
        var senderUserId = Guid.NewGuid();
        var receiverUserId = Guid.NewGuid();
        var senderWallet = Wallet.Create(senderUserId);
        senderWallet.Deposit(10000000m);
        senderWallet.SetPin("$2a$11$samplePinHash");
        senderWallet.UpdateSettings(50000m, 1000000m, 5000000m);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(senderUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(senderWallet);
        _pinHasherMock.Setup(p => p.VerifyPin("123456", "$2a$11$samplePinHash"))
            .Returns(true);
        _walletRepoMock.Setup(r => r.GetDailySpentAmountAsync(senderWallet.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(4500000m); // 4.5M + 1M = 5.5M > 5M

        var handler = new TransferWalletCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<TransferWalletCommandHandler>.Instance);

        var command = new TransferWalletCommand(senderUserId, receiverUserId, 1000000m, "123456");

        // Act
        var act = () => handler.Handle(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*hạn mức chi tiêu tối đa trong ngày*");
    }

    [Fact]
    public async Task TransferWallet_WithReceiverPhone_ShouldResolveUserIdAndTransferSuccessfully()
    {
        // Arrange
        var senderUserId = Guid.NewGuid();
        var receiverUserId = Guid.NewGuid();
        var senderWallet = Wallet.Create(senderUserId);
        senderWallet.Deposit(500000m);
        senderWallet.SetPin("$2a$11$samplePinHash");

        var receiverContact = new UserContactInfo(receiverUserId, "receiver@example.com", "0987654321", "Tran Thi B");

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(senderUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(senderWallet);
        _pinHasherMock.Setup(p => p.VerifyPin("123456", "$2a$11$samplePinHash"))
            .Returns(true);
        _walletRepoMock.Setup(r => r.GetDailySpentAmountAsync(senderWallet.Id, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0m);
        _userContactGatewayMock.Setup(g => g.GetUserByPhoneAsync("0987654321", It.IsAny<CancellationToken>()))
            .ReturnsAsync(receiverContact);

        var handler = new TransferWalletCommandHandler(
            _walletRepoMock.Object,
            _unitOfWorkMock.Object,
            _pinHasherMock.Object,
            NullLogger<TransferWalletCommandHandler>.Instance,
            _userContactGatewayMock.Object);

        var command = new TransferWalletCommand(
            SenderUserId: senderUserId,
            ReceiverUserId: null,
            Amount: 100000m,
            Pin: "123456",
            Note: "Chuyen tien qua so dien thoai",
            ReceiverPhone: "0987654321");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.ReceiverUserId.Should().Be(receiverUserId);
        result.Amount.Should().Be(100000m);
        result.RemainingBalance.Should().Be(400000m);
    }

    // -------------------------------------------------------------
    // 12. GetWalletQrHandler
    // -------------------------------------------------------------
    [Fact]
    public async Task GetWalletQr_WhenCalled_ShouldReturnValidWalletQrDto()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(userId);

        _walletRepoMock.Setup(r => r.GetByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(wallet);
        _walletQrServiceMock.Setup(q => q.GenerateStaticQrPayload(userId, wallet.Id))
            .Returns($"SPACEIN:WALLET:{userId}:{wallet.Id}:abcd1234efgh5678");
        _walletQrServiceMock.Setup(q => q.BuildQrImageUrl(It.IsAny<string>(), It.IsAny<int>()))
            .Returns("https://api.qrserver.com/v1/create-qr-code/?size=250x250&data=test");
        _userContactGatewayMock.Setup(g => g.GetUserContactAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(userId, "u@example.com", "0912345678", "Nguyen Van A"));

        var handler = new GetWalletQrHandler(
            _walletRepoMock.Object,
            _walletQrServiceMock.Object,
            _unitOfWorkMock.Object,
            NullLogger<GetWalletQrHandler>.Instance,
            _userContactGatewayMock.Object);

        var query = new GetWalletQrQuery(userId);

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.UserId.Should().Be(userId);
        result.WalletId.Should().Be(wallet.Id);
        result.UserName.Should().Be("Nguyen Van A");
        result.QrData.Should().Contain("SPACEIN:WALLET");
    }

    // -------------------------------------------------------------
    // 13. LookupWalletRecipientHandler
    // -------------------------------------------------------------
    /// <summary>Checks which name is returned for active and locked phone lookup recipients.</summary>
    /// <param name="isWalletActive">Whether the recipient can receive transfers.</param>
    /// <param name="expectedName">The expected display name.</param>
    /// <returns>A task that represents the test execution.</returns>
    [Theory]
    [InlineData(true, "Tran Thi B")]
    [InlineData(false, "Tran T*** B")]
    public async Task LookupRecipient_ByPhone_ShouldReturnRecipientDto(bool isWalletActive, string expectedName)
    {
        // Arrange
        var currentUserId = Guid.NewGuid();
        var recipientUserId = Guid.NewGuid();
        var contact = new UserContactInfo(recipientUserId, "b@example.com", "0987654321", "Tran Thi B");
        var recipientWallet = Wallet.Create(recipientUserId);
        if (!isWalletActive)
        {
            recipientWallet.Lock();
        }
        _walletRepoMock.Setup(r => r.GetByUserIdAsync(recipientUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(recipientWallet);

        _userContactGatewayMock.Setup(g => g.GetUserByPhoneAsync("0987654321", It.IsAny<CancellationToken>()))
            .ReturnsAsync(contact);

        var handler = new LookupWalletRecipientHandler(
            _walletRepoMock.Object,
            _walletQrServiceMock.Object,
            _userContactGatewayMock.Object,
            NullLogger<LookupWalletRecipientHandler>.Instance);

        var query = new LookupWalletRecipientQuery(currentUserId, Phone: "0987654321");

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.UserId.Should().Be(recipientUserId);
        result.FullName.Should().Be(expectedName);
        result.MaskedPhone.Should().Be("098****321");
        result.IsWalletActive.Should().Be(isWalletActive);
    }

    [Fact]
    public async Task LookupRecipient_ByQrData_ShouldDecodeAndReturnRecipientDto()
    {
        // Arrange
        var currentUserId = Guid.NewGuid();
        var recipientUserId = Guid.NewGuid();
        var walletId = Guid.NewGuid();
        var qrData = $"SPACEIN:WALLET:{recipientUserId}:{walletId}:sig";

        _walletQrServiceMock.Setup(q => q.DecodeStaticQr(qrData))
            .Returns(new DecodedWalletQrResult(true, recipientUserId, walletId, null));
        _userContactGatewayMock.Setup(g => g.GetUserContactAsync(recipientUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserContactInfo(recipientUserId, "c@example.com", "0933333333", "Le Van C"));

        var handler = new LookupWalletRecipientHandler(
            _walletRepoMock.Object,
            _walletQrServiceMock.Object,
            _userContactGatewayMock.Object,
            NullLogger<LookupWalletRecipientHandler>.Instance);

        var query = new LookupWalletRecipientQuery(currentUserId, QrData: qrData);

        // Act
        var result = await handler.Handle(query, CancellationToken.None);

        // Assert
        result.Should().NotBeNull();
        result.UserId.Should().Be(recipientUserId);
        result.FullName.Should().Be("Le V*** C");
    }

    [Fact]
    public async Task LookupRecipient_WhenSelfLookup_ShouldThrowBadRequestException()
    {
        // Arrange
        var currentUserId = Guid.NewGuid();
        var contact = new UserContactInfo(currentUserId, "self@example.com", "0911111111", "Self User");

        _userContactGatewayMock.Setup(g => g.GetUserByPhoneAsync("0911111111", It.IsAny<CancellationToken>()))
            .ReturnsAsync(contact);

        var handler = new LookupWalletRecipientHandler(
            _walletRepoMock.Object,
            _walletQrServiceMock.Object,
            _userContactGatewayMock.Object,
            NullLogger<LookupWalletRecipientHandler>.Instance);

        var query = new LookupWalletRecipientQuery(currentUserId, Phone: "0911111111");

        // Act
        var act = () => handler.Handle(query, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*Không thể tự chuyển tiền cho chính mình*");
    }
}
