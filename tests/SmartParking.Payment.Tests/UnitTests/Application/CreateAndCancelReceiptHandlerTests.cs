using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Features.Receipts.Commands.CancelReceipt;
using SmartParking.Payment.Application.Features.Receipts.Commands.CreateReceipt;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using Xunit;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class CreateAndCancelReceiptHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock = new();
    private readonly Mock<IReceiptRepository> _receiptRepoMock = new();
    private readonly Mock<IInvoiceAuditLogRepository> _auditRepoMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();

    private readonly CreateReceiptHandler _createHandler;
    private readonly CreateReceiptCommandValidator _createValidator = new();

    private readonly CancelReceiptHandler _cancelHandler;
    private readonly CancelReceiptCommandValidator _cancelValidator = new();

    public CreateAndCancelReceiptHandlerTests()
    {
        _createHandler = new CreateReceiptHandler(
            _paymentRepoMock.Object,
            _receiptRepoMock.Object,
            _auditRepoMock.Object,
            _uowMock.Object,
            NullLogger<CreateReceiptHandler>.Instance);

        _cancelHandler = new CancelReceiptHandler(
            _paymentRepoMock.Object,
            _receiptRepoMock.Object,
            _auditRepoMock.Object,
            _uowMock.Object,
            NullLogger<CancelReceiptHandler>.Instance);
    }

    [Fact]
    public async Task CreateReceipt_WhenPaymentNotFound_ShouldThrowNotFoundException()
    {
        var command = new CreateReceiptCommand(Guid.NewGuid());
        _paymentRepoMock.Setup(x => x.GetByIdAsync(command.PaymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransaction?)null);

        var act = () => _createHandler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage(PaymentMessages.PaymentNotFound);
    }

    [Fact]
    public async Task CreateReceipt_WhenPaymentNotCompleted_ShouldThrowBadRequestException()
    {
        var payment = PaymentTransaction.Create("REF_PENDING", 20000m, "Parking", PaymentMethod.Vnpay, PaymentType.SessionFee);

        _paymentRepoMock.Setup(x => x.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);

        var command = new CreateReceiptCommand(payment.Id);
        var act = () => _createHandler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage(PaymentMessages.PaymentNotCompleted);
    }

    [Fact]
    public async Task CreateReceipt_WhenReceiptAlreadyExists_ShouldReturnExistingReceiptIdempotently()
    {
        var payment = PaymentTransaction.Create("REF_DONE", 20000m, "Parking", PaymentMethod.Vnpay, PaymentType.SessionFee);
        payment.MarkAsSuccess("VNPAY1", "NCB", "1", "ATM", "00", DateTime.UtcNow);

        var existingReceipt = PaymentReceipt.Create(
            "REC2026111000009",
            payment.Id,
            payment.OrderReferenceId,
            null,
            "Nguyen Van A",
            "51A-123.45",
            20000m,
            PaymentMethod.Vnpay,
            PaymentType.SessionFee);

        _paymentRepoMock.Setup(x => x.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _receiptRepoMock.Setup(x => x.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingReceipt);

        var command = new CreateReceiptCommand(payment.Id);
        var result = await _createHandler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.ReceiptNumber.Should().Be("REC2026111000009");
        _receiptRepoMock.Verify(x => x.AddAsync(It.IsAny<PaymentReceipt>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateReceipt_WhenValidCompletedPayment_ShouldCreateAndAudit()
    {
        var payment = PaymentTransaction.Create("REF_NEW", 50000m, "Parking", PaymentMethod.PayOs, PaymentType.MonthlySubscription);
        payment.MarkAsSuccess("PAYOS1", "0000", "1", "VietQR", "00", DateTime.UtcNow);

        _paymentRepoMock.Setup(x => x.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _receiptRepoMock.Setup(x => x.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentReceipt?)null);
        _receiptRepoMock.Setup(x => x.GetNextSequenceForDateAsync(It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        var command = new CreateReceiptCommand(payment.Id, "Tran Van B", "51B-999.88", "Landmark 81", "In giay");
        var result = await _createHandler.Handle(command, CancellationToken.None);

        result.Should().NotBeNull();
        result.PayerName.Should().Be("Tran Van B");
        result.LicensePlate.Should().Be("51B-999.88");
        result.Status.Should().Be(ReceiptStatus.Issued);

        _receiptRepoMock.Verify(x => x.AddAsync(It.IsAny<PaymentReceipt>(), It.IsAny<CancellationToken>()), Times.Once);
        _auditRepoMock.Verify(x => x.AddAsync(It.Is<InvoiceAuditLog>(a => a.Action == InvoiceAuditAction.CreateReceipt), It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CancelReceipt_WhenReceiptNotFound_ShouldThrowNotFoundException()
    {
        var payment = PaymentTransaction.Create("REF_TEST", 20000m, "Parking", PaymentMethod.Vnpay, PaymentType.SessionFee);

        _paymentRepoMock.Setup(x => x.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _receiptRepoMock.Setup(x => x.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentReceipt?)null);

        var command = new CancelReceiptCommand(payment.Id, "Hoan tien giao dich");
        var act = () => _cancelHandler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage(PaymentMessages.ReceiptNotFound);
    }

    [Fact]
    public async Task CancelReceipt_WhenAlreadyCancelled_ShouldThrowBadRequestException()
    {
        var payment = PaymentTransaction.Create("REF_TEST", 20000m, "Parking", PaymentMethod.Vnpay, PaymentType.SessionFee);

        var receipt = PaymentReceipt.Create(
            "REC2026111000001",
            payment.Id,
            payment.OrderReferenceId,
            null,
            null,
            null,
            20000m,
            PaymentMethod.Vnpay,
            PaymentType.SessionFee);
        receipt.Cancel("Lý do ban đầu");

        _paymentRepoMock.Setup(x => x.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _receiptRepoMock.Setup(x => x.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(receipt);

        var command = new CancelReceiptCommand(payment.Id, "Huy lan nua");
        var act = () => _cancelHandler.Handle(command, CancellationToken.None);

        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage(PaymentMessages.ReceiptAlreadyCancelled);
    }

    [Fact]
    public async Task CancelReceipt_WhenIssued_ShouldCancelAndAudit()
    {
        var payment = PaymentTransaction.Create("REF_TEST", 20000m, "Parking", PaymentMethod.Vnpay, PaymentType.SessionFee);

        var receipt = PaymentReceipt.Create(
            "REC2026111000001",
            payment.Id,
            payment.OrderReferenceId,
            null,
            null,
            null,
            20000m,
            PaymentMethod.Vnpay,
            PaymentType.SessionFee);

        _paymentRepoMock.Setup(x => x.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _receiptRepoMock.Setup(x => x.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(receipt);

        var command = new CancelReceiptCommand(payment.Id, "Khách hàng khiếu nại tính sai giờ");
        var result = await _cancelHandler.Handle(command, CancellationToken.None);

        result.Status.Should().Be(ReceiptStatus.Cancelled);
        _receiptRepoMock.Verify(x => x.Update(It.Is<PaymentReceipt>(r => r.Status == ReceiptStatus.Cancelled)), Times.Once);
        _auditRepoMock.Verify(x => x.AddAsync(It.Is<InvoiceAuditLog>(a => a.Action == InvoiceAuditAction.CancelReceipt), It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Huy")] // Dưới 5 ký tự
    public void CancelValidator_WhenReasonTooShort_ShouldFailValidation(string invalidReason)
    {
        var command = new CancelReceiptCommand(Guid.NewGuid(), invalidReason);
        var result = _cancelValidator.Validate(command);
        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CancelReceiptCommand.CancellationReason));
    }
}

