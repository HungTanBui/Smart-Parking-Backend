using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.Features.VatInvoices.Commands.ResendVatInvoiceEmail;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class ResendVatInvoiceEmailTests
{
    private sealed class FakeTimeProvider(DateTime utcNow) : TimeProvider
    {
        public DateTime UtcNowValue { get; set; } = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => new(UtcNowValue, TimeSpan.Zero);
    }

    private readonly Mock<IPaymentRepository> _paymentRepo = new();
    private readonly Mock<IVatInvoiceRepository> _vatInvoiceRepo = new();
    private readonly Mock<IInvoiceAuditLogRepository> _auditRepo = new();
    private readonly Mock<IVatInvoiceHtmlRenderer> _htmlRenderer = new();
    private readonly Mock<IVatInvoiceEmailService> _emailService = new();
    private readonly Mock<IUnitOfWork> _uow = new();

    [Fact]
    public void InMemoryVatInvoiceResendLimiter_ShouldEnforce60SecondCooldownPerPaymentId()
    {
        var time = new FakeTimeProvider(new DateTime(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc));
        var limiter = new InMemoryVatInvoiceResendLimiter(time);
        var paymentA = Guid.NewGuid();
        var paymentB = Guid.NewGuid();

        limiter.TryAcquire(paymentA).Should().Be((true, 0));
        limiter.TryAcquire(paymentB).Should().Be((true, 0));

        time.UtcNowValue = time.UtcNowValue.AddSeconds(15);
        var blocked = limiter.TryAcquire(paymentA);
        blocked.Allowed.Should().BeFalse();
        blocked.RetryAfterSeconds.Should().Be(45);

        time.UtcNowValue = time.UtcNowValue.AddSeconds(45);
        limiter.TryAcquire(paymentA).Should().Be((true, 0));
    }

    [Fact]
    public async Task InMemoryVatInvoiceResendLimiter_ConcurrentCalls_ShouldAllowOnlyOne()
    {
        var time = new FakeTimeProvider(new DateTime(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc));
        var limiter = new InMemoryVatInvoiceResendLimiter(time);
        var paymentId = Guid.NewGuid();

        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(() => limiter.TryAcquire(paymentId))));

        results.Count(r => r.Allowed).Should().Be(1);
        results.Count(r => !r.Allowed && r.RetryAfterSeconds == 60).Should().Be(11);
    }

    [Fact]
    public async Task Handle_WhenPaymentNotFound_ShouldThrowNotFoundException()
    {
        var handler = CreateHandler(new InMemoryVatInvoiceResendLimiter());
        _paymentRepo.Setup(r => r.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransaction?)null);

        var act = () => handler.Handle(new ResendVatInvoiceEmailCommand(Guid.NewGuid()), CancellationToken.None);

        (await act.Should().ThrowAsync<NotFoundException>())
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_PAYMENT_NOT_FOUND);
    }

    [Fact]
    public async Task Handle_WhenVatInvoiceNotFound_ShouldThrowNotFoundException()
    {
        var payment = CreateCompletedPayment();
        var handler = CreateHandler(new InMemoryVatInvoiceResendLimiter());
        _paymentRepo.Setup(r => r.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(payment);
        _vatInvoiceRepo.Setup(r => r.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((VatInvoice?)null);

        var act = () => handler.Handle(new ResendVatInvoiceEmailCommand(payment.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<NotFoundException>())
            .Which.ErrorCode.Should().Be(ErrorCodes.CODE_VAT_INVOICE_NOT_FOUND);
    }

    [Fact]
    public async Task Handle_WhenCooldownActive_ShouldThrowBadRequestExceptionWithRetrySeconds()
    {
        var payment = CreateCompletedPayment();
        var invoice = CreateInvoice(payment);
        var limiterMock = new Mock<IVatInvoiceResendLimiter>();
        limiterMock.Setup(l => l.TryAcquire(payment.Id)).Returns((false, 42));

        var handler = CreateHandler(limiterMock.Object);
        _paymentRepo.Setup(r => r.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(payment);
        _vatInvoiceRepo.Setup(r => r.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(invoice);

        var act = () => handler.Handle(new ResendVatInvoiceEmailCommand(payment.Id), CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BadRequestException>()).Which;
        ex.ErrorCode.Should().Be(ErrorCodes.CODE_VAT_INVOICE_RESEND_COOLDOWN);
        ex.Message.Should().Be("Vui lòng đợi 42 giây trước khi gửi lại email hóa đơn.");
        _emailService.Verify(e => e.SendVatInvoiceEmailAsync(It.IsAny<VatInvoice>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenValid_ShouldSendEmailRecordAuditAndReturnDto()
    {
        var payment = CreateCompletedPayment();
        var invoice = CreateInvoice(payment);
        var handler = CreateHandler(new InMemoryVatInvoiceResendLimiter());

        _paymentRepo.Setup(r => r.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(payment);
        _vatInvoiceRepo.Setup(r => r.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>())).ReturnsAsync(invoice);
        _htmlRenderer.Setup(r => r.RenderVatInvoiceHtml(invoice, payment)).Returns("<html>VAT</html>");

        InvoiceAuditLog? capturedLog = null;
        _auditRepo.Setup(r => r.AddAsync(It.IsAny<InvoiceAuditLog>(), It.IsAny<CancellationToken>()))
            .Callback<InvoiceAuditLog, CancellationToken>((log, _) => capturedLog = log)
            .Returns(Task.CompletedTask);

        var result = await handler.Handle(
            new ResendVatInvoiceEmailCommand(payment.Id, ActorId: null, ActorEmail: "user@example.com", IpAddress: "127.0.0.1", UserAgent: "UnitTest"),
            CancellationToken.None);

        result.PaymentId.Should().Be(payment.Id);
        result.InvoiceNumber.Should().Be(invoice.InvoiceNumber);
        _emailService.Verify(e => e.SendVatInvoiceEmailAsync(invoice, "<html>VAT</html>", It.IsAny<CancellationToken>()), Times.Once);
        _uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);

        capturedLog.Should().NotBeNull();
        capturedLog!.Action.Should().Be(InvoiceAuditAction.ResendEmail);
        capturedLog.InvoiceId.Should().Be(invoice.Id);
        capturedLog.PaymentId.Should().Be(payment.Id);
        capturedLog.ActorId.Should().Be(payment.UserId);
        capturedLog.Details.Should().NotContain("buyer@example.com");
    }

    private ResendVatInvoiceEmailHandler CreateHandler(IVatInvoiceResendLimiter limiter) => new(
        _paymentRepo.Object,
        _vatInvoiceRepo.Object,
        _auditRepo.Object,
        _htmlRenderer.Object,
        _emailService.Object,
        limiter,
        _uow.Object,
        NullLogger<ResendVatInvoiceEmailHandler>.Instance);

    private static PaymentTransaction CreateCompletedPayment()
    {
        var tx = PaymentTransaction.Create("REF_VAT_1", 110000m, "Phi do xe", PaymentMethod.Vnpay, PaymentType.SessionFee, userId: Guid.NewGuid());
        tx.MarkAsCompleted("VNP_1", "NCB", "1", "ATM", "00", DateTime.UtcNow);
        return tx;
    }

    private static VatInvoice CreateInvoice(PaymentTransaction payment) =>
        VatInvoice.Create(
            invoiceNumber: "0000001",
            invoiceSerial: "1C26TMM",
            paymentId: payment.Id,
            receiptId: null,
            userId: payment.UserId,
            sellerName: "Smart Parking",
            sellerTaxCode: "0318999888",
            sellerAddress: "HCM",
            sellerPhone: "19008888",
            buyerCompanyName: "ABC Co",
            buyerTaxCode: "0312345678",
            buyerAddress: "Q1",
            buyerEmail: "buyer@example.com",
            buyerName: "Nguyen Van A",
            totalAmount: payment.Amount,
            vatRate: 0.10m,
            amountInWords: "Mot tram muoi nghin dong");
}
