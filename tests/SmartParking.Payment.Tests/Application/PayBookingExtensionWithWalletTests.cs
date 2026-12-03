using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.Wallet.Commands.PayBookingWithWallet;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.Application;

/// <summary>
/// Unit tests verifying wallet payments for reservation extension orders and backward compatibility for booking deposits.
/// </summary>
public class PayBookingExtensionWithWalletTests
{
    private readonly Mock<IWalletRepository> _walletRepo = new();
    private readonly Mock<IPaymentRepository> _paymentRepo = new();
    private readonly Mock<IBookingServiceGateway> _bookingGateway = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IPinHasher> _pinHasher = new();

    public PayBookingExtensionWithWalletTests()
    {
        _pinHasher.Setup(p => p.VerifyPin("123456", "HASHED_PIN")).Returns(true);
        _walletRepo.Setup(w => w.GetDailySpentAmountAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0m);
        _unitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
    }

    [Fact]
    public async Task PayExtensionOrder_WithWallet_ChargesExtensionAmountAsBookingExtension()
    {
        var userId = Guid.NewGuid();
        var extensionId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, initialBalance: 100_000m, pinHash: "HASHED_PIN");

        _walletRepo.Setup(w => w.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        _paymentRepo
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(extensionId.ToString(), PaymentType.BookingExtension, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());

        PaymentTransaction? createdTx = null;
        _paymentRepo
            .Setup(p => p.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentTransaction, CancellationToken>((tx, _) => createdTx = tx)
            .Returns(Task.CompletedTask);

        _bookingGateway
            .Setup(g => g.GetBookingDetailsAsync(extensionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingDetails(
                Id: extensionId,
                Code: "RES-20261210-123456",
                UserId: userId,
                ParkingLotId: lotId,
                SlotId: Guid.NewGuid(),
                SlotCode: "A-01",
                PlateNumber: "51A-12345",
                Status: "AwaitingPayment",
                TotalAmount: 20_000m,
                IsHoldExpired: false,
                HoldExpiresAt: DateTime.UtcNow.AddHours(1),
                OrderKind: "ReservationExtension",
                IsExtensionOrder: true,
                ExtensionAmount: 20_000m));

        _bookingGateway
            .Setup(g => g.ConfirmBookingWithOutcomeAsync(
                extensionId,
                It.IsAny<Guid>(),
                20_000L,
                "BookingExtension",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingConfirmationResult(BookingConfirmationStatus.Confirmed));

        var handler = CreateHandler();

        var result = await handler.Handle(
            new PayBookingWithWalletCommand(userId, extensionId, Pin: "123456"),
            CancellationToken.None);

        result.Status.Should().Be("Completed");
        result.AmountPaid.Should().Be(20_000m);
        result.RemainingBalance.Should().Be(80_000m);
        wallet.Balance.Should().Be(80_000m);

        createdTx.Should().NotBeNull();
        createdTx!.PaymentType.Should().Be(PaymentType.BookingExtension);
        createdTx.OrderReferenceId.Should().Be(extensionId.ToString());
        createdTx.Amount.Should().Be(20_000m);

        _bookingGateway.Verify(
            g => g.ConfirmBookingWithOutcomeAsync(
                extensionId,
                createdTx.Id,
                20_000L,
                "BookingExtension",
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task PayExtensionOrder_WhenAlreadyPaid_ThrowsConflict()
    {
        var userId = Guid.NewGuid();
        var extensionId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, initialBalance: 100_000m, pinHash: "HASHED_PIN");

        var existingTx = PaymentTransaction.Create(
            "PAY_EXT_EXISTING",
            20_000m,
            "Existing extension payment",
            PaymentMethod.Wallet,
            PaymentType.BookingExtension,
            extensionId.ToString(),
            userId);
        existingTx.MarkAsCompleted("PAY_EXT_EXISTING", "WALLET", "PAY_EXT_EXISTING", "INTERNAL_WALLET", "00", DateTime.UtcNow);

        _walletRepo.Setup(w => w.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        _paymentRepo
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(extensionId.ToString(), PaymentType.BookingExtension, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { existingTx });

        _bookingGateway
            .Setup(g => g.GetBookingDetailsAsync(extensionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingDetails(
                Id: extensionId,
                Code: "RES-20261210-123456",
                UserId: userId,
                ParkingLotId: Guid.NewGuid(),
                SlotId: Guid.NewGuid(),
                SlotCode: "A-01",
                PlateNumber: "51A-12345",
                Status: "AwaitingPayment",
                TotalAmount: 20_000m,
                IsHoldExpired: false,
                HoldExpiresAt: DateTime.UtcNow.AddHours(1),
                OrderKind: "ReservationExtension",
                IsExtensionOrder: true,
                ExtensionAmount: 20_000m));

        var handler = CreateHandler();

        var act = () => handler.Handle(
            new PayBookingWithWalletCommand(userId, extensionId, Pin: "123456"),
            CancellationToken.None);

        var ex = await act.Should().ThrowAsync<ConflictException>();
        ex.Which.ErrorCode.Should().Be(ErrorCodes.CODE_BOOKING_ALREADY_PAID);
    }

    [Fact]
    public async Task PayRegularBooking_RemainsUnchangedWithBookingDeposit()
    {
        var userId = Guid.NewGuid();
        var bookingId = Guid.NewGuid();
        var wallet = Wallet.Create(userId, initialBalance: 100_000m, pinHash: "HASHED_PIN");

        _walletRepo.Setup(w => w.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        _paymentRepo
            .Setup(p => p.GetCompletedByOrderReferenceIdAsync(bookingId.ToString(), It.IsAny<PaymentType>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<PaymentTransaction>());

        PaymentTransaction? createdTx = null;
        _paymentRepo
            .Setup(p => p.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentTransaction, CancellationToken>((tx, _) => createdTx = tx)
            .Returns(Task.CompletedTask);

        _bookingGateway
            .Setup(g => g.GetBookingDetailsAsync(bookingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingDetails(
                Id: bookingId,
                Code: "RES-20261210-999999",
                UserId: userId,
                ParkingLotId: Guid.NewGuid(),
                SlotId: Guid.NewGuid(),
                SlotCode: "B-02",
                PlateNumber: "51A-99999",
                Status: "Pending",
                TotalAmount: 40_000m,
                IsHoldExpired: false,
                HoldExpiresAt: DateTime.UtcNow.AddMinutes(10)));

        _bookingGateway
            .Setup(g => g.ConfirmBookingWithOutcomeAsync(
                bookingId,
                It.IsAny<Guid>(),
                40_000L,
                "BookingDeposit",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BookingConfirmationResult(BookingConfirmationStatus.Confirmed));

        var handler = CreateHandler();

        var result = await handler.Handle(
            new PayBookingWithWalletCommand(userId, bookingId, Pin: "123456"),
            CancellationToken.None);

        result.Status.Should().Be("Completed");
        result.AmountPaid.Should().Be(40_000m);
        createdTx.Should().NotBeNull();
        createdTx!.PaymentType.Should().Be(PaymentType.BookingDeposit);
    }

    private PayBookingWithWalletCommandHandler CreateHandler() =>
        new(
            _walletRepo.Object,
            _paymentRepo.Object,
            _bookingGateway.Object,
            _unitOfWork.Object,
            NullLogger<PayBookingWithWalletCommandHandler>.Instance,
            _pinHasher.Object);
}
