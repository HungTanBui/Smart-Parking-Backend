using System.Reflection;
using System.Security.Claims;
using FluentAssertions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.API.Controllers;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Common.Services;
using SmartParking.Payment.Application.Features.Payments.Commands.MarkCashRefundPaidOut;
using SmartParking.Payment.Application.Features.Payments.Queries.GetPendingCashRefunds;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class CashRefundAtCounterTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _bookingId = Guid.NewGuid();
    private readonly Guid _lot = Guid.NewGuid();
    private readonly Guid _staff = Guid.NewGuid();
    private readonly Wallet _wallet;
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<IPaymentRepository> _payments = new();
    private readonly Mock<IBookingServiceGateway> _bookings = new();
    private readonly Mock<IParkingLotGateway> _lots = new();
    private readonly Mock<IUnitOfWork> _uow = new();
    private readonly List<PaymentTransaction> _added = [];
    private readonly HashSet<string> _walletRefundRefs = [];

    public CashRefundAtCounterTests()
    {
        _wallet = Wallet.Create(_userId);
        _wallets.Setup(w => w.GetByUserIdAsync(_userId, It.IsAny<CancellationToken>())).ReturnsAsync(_wallet);
        _wallets.Setup(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<WalletTransaction, CancellationToken>((t, _) =>
            {
                if (!string.IsNullOrEmpty(t.ReferenceId))
                {
                    _walletRefundRefs.Add(t.ReferenceId);
                }
            })
            .Returns(Task.CompletedTask);
        _wallets.Setup(w => w.HasRefundForReferenceAsync(_wallet.Id, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, string r, CancellationToken _) => _walletRefundRefs.Contains(r));
        _payments.Setup(p => p.AddAsync(It.IsAny<PaymentTransaction>(), It.IsAny<CancellationToken>()))
            .Callback<PaymentTransaction, CancellationToken>((t, _) => _added.Add(t)).Returns(Task.CompletedTask);
        _payments.Setup(p => p.GetByReferenceAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string r, CancellationToken _) => _added.FirstOrDefault(a => a.TransactionReference == r));
        _lots.Setup(l => l.IsStaffOnDutyAsync(_staff, _lot, It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    private PaymentTransaction CashDeposit(Guid? userIdOverride)
    {
        var tx = PaymentTransaction.Create("CASH_abc", 90000m, "cash", PaymentMethod.Cash, PaymentType.BookingDeposit,
            _bookingId.ToString(), userIdOverride, _lot);
        tx.MarkAsCompleted("CASH_abc", "CASH", null, "CASH_COUNTER", "00", DateTime.UtcNow);
        return tx;
    }

    private PaymentTransaction CashDeposit() => CashDeposit(_userId);

    private ReservationRefundService Service(string status, PaymentTransaction deposit, int percent = 100)
    {
        _payments.Setup(p => p.GetCompletedByOrderReferenceIdAsync(_bookingId.ToString(), PaymentType.BookingDeposit, It.IsAny<CancellationToken>()))
            .ReturnsAsync([deposit]);
        _bookings.Setup(b => b.GetBookingDetailsAsync(_bookingId, It.IsAny<CancellationToken>())).ReturnsAsync(
            new BookingDetails(_bookingId, "BK-1", _userId, _lot, Guid.NewGuid(), "A-01", "51F-12345", status, 90000m, false, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5), percent));
        return new ReservationRefundService(_payments.Object, _wallets.Object, _bookings.Object, _uow.Object,
            NullLogger<ReservationRefundService>.Instance);
    }

    [Fact]
    public async Task CancelledCashDeposit_WithUser_RefundsToWallet_WithoutCashEntry()
    {
        var service = Service("Cancelled", CashDeposit());

        var refunded = await service.SettleAsync(_bookingId, 100, "cancel");

        refunded.Should().Be(90000m);
        _wallet.Balance.Should().Be(90000m);
        _added.Should().BeEmpty();
        _wallets.Verify(w => w.AddTransactionAsync(It.IsAny<WalletTransaction>(), It.IsAny<CancellationToken>()), Times.Once);
        _uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CancelledCashDeposit_AtZeroPercent_RefundsNothing()
    {
        var service = Service("Cancelled", CashDeposit(), 0);

        var refunded = await service.SettleAsync(_bookingId, 0, "late cancel");

        refunded.Should().Be(0m);
        _wallet.Balance.Should().Be(0m);
        _added.Should().BeEmpty();
        _uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CancelledCashDeposit_SettledTwice_CreditsWalletOnce()
    {
        var service = Service("Cancelled", CashDeposit());

        var first = await service.SettleAsync(_bookingId, 100, "cancel");
        var second = await service.SettleAsync(_bookingId, 100, "cancel");

        first.Should().Be(90000m);
        second.Should().Be(0m);
        _wallet.Balance.Should().Be(90000m);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task CashRefund_AtFiftyPercent_CreditsHalfToWallet()
    {
        var service = Service("Cancelled", CashDeposit(), 50);

        await service.SettleAsync(_bookingId, 50, "cancel");

        _wallet.Balance.Should().Be(45000m);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task CancelledAnonymousCashDeposit_QueuesPendingCashRefund()
    {
        var service = Service("Cancelled", CashDeposit(userIdOverride: null));

        var queued = await service.SettleAsync(_bookingId, 100, "cancel");

        queued.Should().Be(90000m);
        var refund = _added.Should().ContainSingle().Subject;
        refund.PaymentType.Should().Be(PaymentType.CashRefund);
        refund.Status.Should().Be(PaymentStatus.Pending);
        refund.TransactionReference.Should().Be("CASHREFUND_CASH_abc");
        refund.Amount.Should().Be(90000m);
        _wallet.Balance.Should().Be(0m);
    }

    [Fact]
    public async Task WalletDeposit_StillRefundsToWallet_WithoutCashEntry()
    {
        var deposit = PaymentTransaction.Create("VNP_1", 90000m, "d", PaymentMethod.Vnpay, PaymentType.BookingDeposit, _bookingId.ToString(), _userId);
        deposit.MarkAsCompleted("1", "NCB", "1", "ATM", "00", DateTime.UtcNow);
        var service = Service("Cancelled", deposit);

        var refunded = await service.SettleAsync(_bookingId, 100, "cancel");

        refunded.Should().Be(90000m);
        _wallet.Balance.Should().Be(90000m);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task PendingCashRefunds_ListedForStaffOfTheLot()
    {
        var refund = PaymentTransaction.CreateCashRefund(CashDeposit(), 90000m, "cancel");
        _payments.Setup(p => p.GetPendingCashRefundsByLotAsync(_lot, It.IsAny<CancellationToken>())).ReturnsAsync([refund]);
        var handler = new GetPendingCashRefundsHandler(_payments.Object, _lots.Object);

        var result = await handler.Handle(new GetPendingCashRefundsQuery(_lot, _staff, false, false, true), default);

        var item = result.Should().ContainSingle().Subject;
        item.Id.Should().Be(refund.Id);
        item.ReservationId.Should().Be(_bookingId.ToString());
        item.Amount.Should().Be(90000m);
    }

    [Fact]
    public async Task PendingCashRefunds_StaffOfAnotherLot_Throws403()
    {
        var handler = new GetPendingCashRefundsHandler(_payments.Object, _lots.Object);

        var act = () => handler.Handle(new GetPendingCashRefundsQuery(Guid.NewGuid(), _staff, false, false, true), default);

        await act.Should().ThrowAsync<ForbiddenException>();
        _payments.Verify(p => p.GetPendingCashRefundsByLotAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private PaymentTransaction PendingRefund()
    {
        var refund = PaymentTransaction.CreateCashRefund(CashDeposit(), 90000m, "cancel");
        _payments.Setup(p => p.GetByIdAsync(refund.Id, It.IsAny<CancellationToken>())).ReturnsAsync(refund);
        // The database claim succeeds once, like the conditional UPDATE in PaymentRepository.
        _payments.SetupSequence(p => p.TryClaimCashRefundAsync(refund.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true).ReturnsAsync(false);
        return refund;
    }

    private MarkCashRefundPaidOutHandler PaidOutHandler() => new(_payments.Object, _lots.Object, _uow.Object);

    [Fact]
    public async Task PaidOut_CompletesRefund_AndSecondCallIs409()
    {
        var refund = PendingRefund();
        var command = new MarkCashRefundPaidOutCommand(refund.Id, _staff, false, false, true, "handed over");

        var result = await PaidOutHandler().Handle(command, default);

        result.Status.Should().Be("Completed");
        refund.Status.Should().Be(PaymentStatus.Completed);
        refund.OrderInfo.Should().Contain(_staff.ToString()).And.Contain("handed over");
        var second = () => PaidOutHandler().Handle(command, default);
        (await second.Should().ThrowAsync<ConflictException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_CASH_REFUND_ALREADY_PAID);
        _uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PaidOut_StaffOfAnotherLot_Throws403_AndStaysPending()
    {
        var refund = PendingRefund();
        _lots.Setup(l => l.IsStaffOnDutyAsync(_staff, _lot, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var act = () => PaidOutHandler().Handle(new MarkCashRefundPaidOutCommand(refund.Id, _staff, false, false, true), default);

        await act.Should().ThrowAsync<ForbiddenException>();
        refund.Status.Should().Be(PaymentStatus.Pending);
    }

    [Fact]
    public async Task PaidOut_RowWithoutLot_IsAdminOnly()
    {
        var legacy = PaymentTransaction.Create("CASHREFUND_old", 1000m, "x", PaymentMethod.Cash, PaymentType.CashRefund, _bookingId.ToString());
        _payments.Setup(p => p.GetByIdAsync(legacy.Id, It.IsAny<CancellationToken>())).ReturnsAsync(legacy);
        _payments.Setup(p => p.TryClaimCashRefundAsync(legacy.Id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var asStaff = () => PaidOutHandler().Handle(new MarkCashRefundPaidOutCommand(legacy.Id, _staff, false, false, true), default);
        await asStaff.Should().ThrowAsync<ForbiddenException>();

        var asAdmin = await PaidOutHandler().Handle(new MarkCashRefundPaidOutCommand(legacy.Id, _staff, true, false, false), default);
        asAdmin.Status.Should().Be("Completed");
    }

    [Fact]
    public async Task PaidOut_NotACashRefund_Throws404()
    {
        var other = CashDeposit();
        _payments.Setup(p => p.GetByIdAsync(other.Id, It.IsAny<CancellationToken>())).ReturnsAsync(other);

        var act = () => PaidOutHandler().Handle(new MarkCashRefundPaidOutCommand(other.Id, _staff, true, false, false), default);

        (await act.Should().ThrowAsync<NotFoundException>()).Which.ErrorCode.Should().Be(ErrorCodes.CODE_CASH_REFUND_NOT_FOUND);
    }

    [Theory]
    [InlineData(nameof(PaymentsController.GetPendingCashRefunds))]
    [InlineData(nameof(PaymentsController.MarkCashRefundPaidOut))]
    public void CashRefundEndpoints_AreRestrictedToStaffManagerAdmin(string action)
    {
        var auth = typeof(PaymentsController).GetMethod(action)!.GetCustomAttribute<AuthorizeAttribute>();

        auth!.Roles.Should().Be("Staff,Manager,Admin");
    }

    [Fact]
    public async Task PaidOutEndpoint_PassesClaimsAndNoteToCommand()
    {
        MarkCashRefundPaidOutCommand? sent = null;
        var sender = new Mock<ISender>();
        sender.Setup(s => s.Send(It.IsAny<MarkCashRefundPaidOutCommand>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<MarkCashRefundPaidOutResult>, CancellationToken>((c, _) => sent = (MarkCashRefundPaidOutCommand)c)
            .ReturnsAsync(new MarkCashRefundPaidOutResult(Guid.NewGuid(), 1m, "Completed", DateTime.UtcNow));
        var controller = new PaymentsController(sender.Object, NullLogger<PaymentsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, _staff.ToString()), new Claim(ClaimTypes.Role, "Manager")], "test"))
                }
            }
        };
        var id = Guid.NewGuid();

        var result = await controller.MarkCashRefundPaidOut(id, new SmartParking.Payment.API.DTOs.MarkCashRefundPaidOutRequest { Note = "n" }, default);

        result.Should().BeOfType<OkObjectResult>();
        sent.Should().NotBeNull();
        sent!.CashRefundId.Should().Be(id);
        sent.StaffUserId.Should().Be(_staff);
        sent.IsManager.Should().BeTrue();
        sent.IsStaff.Should().BeFalse();
        sent.Note.Should().Be("n");
    }

    [Fact]
    public async Task PaidOut_WhenAnotherStaffClaimedItFirst_Throws409()
    {
        var refund = PendingRefund();
        _payments.Setup(p => p.TryClaimCashRefundAsync(refund.Id, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var act = () => PaidOutHandler().Handle(new MarkCashRefundPaidOutCommand(refund.Id, _staff, false, false, true), default);

        await act.Should().ThrowAsync<ConflictException>();
        _uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
