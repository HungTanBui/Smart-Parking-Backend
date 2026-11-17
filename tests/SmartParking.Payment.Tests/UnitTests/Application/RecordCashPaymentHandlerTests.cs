using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.Payments.Commands.RecordCashPayment;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class RecordCashPaymentHandlerTests
{
    private readonly Guid _staff = Guid.NewGuid();
    private readonly Guid _lot = Guid.NewGuid();
    private readonly Guid _bookingId = Guid.NewGuid();
    private readonly Mock<IPaymentRepository> _payments = new();
    private readonly Mock<IBookingServiceGateway> _bookings = new();
    private readonly Mock<IParkingLotGateway> _lots = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly List<PaymentTransaction> _added = [];

    public RecordCashPaymentHandlerTests()
    {
        _payments.Setup(p => p.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentTransaction, CancellationToken>((t, _) => _added.Add(t)).Returns(Task.CompletedTask);
        _payments.Setup(p => p.GetCompletedByOrderReferenceIdAsync(It.IsAny<string>(), It.IsAny<PaymentType>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction>());
        _lots.Setup(l => l.IsStaffOnDutyAsync(_staff, _lot, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _bookings.Setup(b => b.ConfirmBookingAsync(_bookingId, It.IsAny<Guid>(), 90000, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        SetBooking("Pending");
    }

    private RecordCashPaymentHandler Handler() =>
        new(_payments.Object, _bookings.Object, _lots.Object, _uow.Object, NullLogger<RecordCashPaymentHandler>.Instance);

    private void SetBooking(string status, Guid? lot = null, bool expired = false) =>
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK1", Guid.NewGuid(), lot ?? _lot, Guid.NewGuid(), "A1", "51A-1", status,
                90000m, expired, DateTime.UtcNow.AddMinutes(10)));

    private RecordCashPaymentCommand Deposit(decimal amount = 90000m, bool staff = true, bool manager = false, bool admin = false) =>
        new(_bookingId.ToString(), PaymentType.BookingDeposit, amount, _lot, _staff, admin, manager, staff, "note");

    [Fact]
    public async Task BookingDeposit_Happy_StoresCompletedCashAndConfirmsBooking()
    {
        var result = await Handler().Handle(Deposit(), default);

        result.Status.Should().Be("Completed");
        _added.Should().ContainSingle().Which.PaymentMethod.Should().Be(PaymentMethod.Cash);
        _added[0].Status.Should().Be(PaymentStatus.Completed);
        _bookings.Verify(b => b.ConfirmBookingAsync(_bookingId, result.PaymentId, 90000, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UnassignedStaff_Throws403_AndWritesNothing()
    {
        _lots.Setup(l => l.IsStaffOnDutyAsync(_staff, _lot, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var act = () => Handler().Handle(Deposit(), default);

        (await act.Should().ThrowAsync<ForbiddenException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_CASH_LOT_FORBIDDEN);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task Manager_OfAnotherLot_Throws403()
    {
        _lots.Setup(l => l.GetLotManagerIdAsync(_lot, It.IsAny<CancellationToken>())).ReturnsAsync(Guid.NewGuid());

        var act = () => Handler().Handle(Deposit(staff: false, manager: true), default);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task Manager_OfTheLot_IsAllowed()
    {
        _lots.Setup(l => l.GetLotManagerIdAsync(_lot, It.IsAny<CancellationToken>())).ReturnsAsync(_staff);

        var result = await Handler().Handle(Deposit(staff: false, manager: true), default);

        result.Amount.Should().Be(90000m);
    }

    [Fact]
    public async Task Admin_IsAllowedWithoutLotLookup()
    {
        await Handler().Handle(Deposit(staff: false, admin: true), default);

        _lots.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task BookingOfAnotherLot_Throws400LotMismatch()
    {
        SetBooking("Pending", lot: Guid.NewGuid());

        var act = () => Handler().Handle(Deposit(), default);

        (await act.Should().ThrowAsync<BadRequestException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_CASH_LOT_MISMATCH);
    }

    [Fact]
    public async Task BookingNotPending_ThrowsConflictNotPayable()
    {
        SetBooking("Cancelled");

        var act = () => Handler().Handle(Deposit(), default);

        (await act.Should().ThrowAsync<ConflictException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_BOOKING_NOT_PAYABLE);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task ExpiredHold_Throws400Expired()
    {
        SetBooking("Pending", expired: true);

        var act = () => Handler().Handle(Deposit(), default);

        (await act.Should().ThrowAsync<BadRequestException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_BOOKING_EXPIRED);
    }

    [Fact]
    public async Task AmountMismatch_Throws400()
    {
        var act = () => Handler().Handle(Deposit(amount: 50000m), default);

        (await act.Should().ThrowAsync<BadRequestException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_PAYMENT_AMOUNT_INVALID);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task AlreadyPaid_ThrowsConflict_WithoutSecondRow()
    {
        var paid = PaymentTransaction.Create("X1", 90000m, "x", PaymentMethod.Vnpay, PaymentType.BookingDeposit, _bookingId.ToString());
        _payments.Setup(p => p.GetCompletedByOrderReferenceIdAsync(_bookingId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { paid });

        var act = () => Handler().Handle(Deposit(), default);

        (await act.Should().ThrowAsync<ConflictException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_BOOKING_ALREADY_PAID);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task ConfirmFails_MarksCashPaymentFailedAndThrows()
    {
        _bookings.Setup(b => b.ConfirmBookingAsync(_bookingId, It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var act = () => Handler().Handle(Deposit(), default);

        (await act.Should().ThrowAsync<BadRequestException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_BOOKING_CONFIRM_FAILED);
        _added.Single().Status.Should().Be(PaymentStatus.Failed);
        _payments.Verify(p => p.Update(_added[0]), Times.Once);
    }

    [Fact]
    public async Task ConcurrentSecondSave_IsReportedAsConflict()
    {
        _uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("unique index"));
        _payments.SetupSequence(p => p.GetCompletedByOrderReferenceIdAsync(_bookingId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction>())
            .ReturnsAsync(new List<PaymentTransaction> { PaymentTransaction.Create("X2", 90000m, "x", PaymentMethod.Cash, PaymentType.BookingDeposit, _bookingId.ToString()) });

        var act = () => Handler().Handle(Deposit(), default);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task SessionFee_Happy_StoresCashWithoutTouchingBooking()
    {
        var cmd = new RecordCashPaymentCommand("sess-1", PaymentType.SessionFee, 30000m, _lot, _staff, false, false, true);

        var result = await Handler().Handle(cmd, default);

        result.PaymentType.Should().Be(PaymentType.SessionFee);
        _added.Single().OrderReferenceId.Should().Be("sess-1");
        _bookings.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SessionFee_AlreadyPaid_ThrowsConflict()
    {
        _payments.Setup(p => p.GetCompletedByOrderReferenceIdAsync("sess-1", PaymentType.SessionFee, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<PaymentTransaction> { PaymentTransaction.Create("X3", 1m, "x", PaymentMethod.Wallet, PaymentType.SessionFee, "sess-1") });
        var cmd = new RecordCashPaymentCommand("sess-1", PaymentType.SessionFee, 30000m, _lot, _staff, false, false, true);

        var act = () => Handler().Handle(cmd, default);

        (await act.Should().ThrowAsync<ConflictException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_SESSION_ALREADY_PAID);
    }

    [Theory]
    [InlineData(PaymentType.WalletTopup, "x", 1000)]
    [InlineData(PaymentType.BookingDeposit, "not-a-guid", 1000)]
    [InlineData(PaymentType.SessionFee, "s", 0)]
    [InlineData(PaymentType.SessionFee, "", 1000)]
    public void Validator_RejectsBadShapes(PaymentType type, string reference, decimal amount)
    {
        var cmd = new RecordCashPaymentCommand(reference, type, amount, _lot, _staff, false, false, true);

        new RecordCashPaymentCommandValidator().Validate(cmd).IsValid.Should().BeFalse();
    }
}
