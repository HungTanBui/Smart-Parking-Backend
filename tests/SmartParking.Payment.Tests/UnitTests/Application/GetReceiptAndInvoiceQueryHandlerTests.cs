using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SmartParking.Payment.Application.Common.Constants;
using SmartParking.Payment.Application.Common.Exceptions;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Application.DTOs;
using SmartParking.Payment.Application.Features.InvoiceAudits.Queries.GetInvoiceAuditLogs;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptByPaymentId;
using SmartParking.Payment.Application.Features.Receipts.Queries.GetReceiptHtmlByPaymentId;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceByPaymentId;
using SmartParking.Payment.Application.Features.VatInvoices.Queries.GetVatInvoiceHtmlByPaymentId;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Domain.Interfaces;
using Xunit;

namespace SmartParking.Payment.Tests.UnitTests.Application;

public class GetReceiptAndInvoiceQueryHandlerTests
{
    private readonly Mock<IPaymentRepository> _paymentRepoMock = new();
    private readonly Mock<IReceiptRepository> _receiptRepoMock = new();
    private readonly Mock<IVatInvoiceRepository> _vatInvoiceRepoMock = new();
    private readonly Mock<IInvoiceAuditLogRepository> _auditRepoMock = new();
    private readonly Mock<IReceiptHtmlRenderer> _receiptHtmlRendererMock = new();
    private readonly Mock<IVatInvoiceHtmlRenderer> _invoiceHtmlRendererMock = new();
    private readonly Mock<IUnitOfWork> _uowMock = new();

    [Fact]
    public async Task GetReceiptByPaymentId_WhenPaymentNotFound_ShouldThrowNotFoundException()
    {
        var handler = new GetReceiptByPaymentIdHandler(
            _paymentRepoMock.Object,
            _receiptRepoMock.Object);

        var paymentId = Guid.NewGuid();
        _paymentRepoMock.Setup(x => x.GetByIdAsync(paymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentTransaction?)null);

        var act = () => handler.Handle(new GetReceiptByPaymentIdQuery(paymentId), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage(PaymentMessages.PaymentNotFound);
    }

    [Fact]
    public async Task GetReceiptByPaymentId_WhenReceiptNotFound_ShouldThrowNotFoundException()
    {
        var handler = new GetReceiptByPaymentIdHandler(
            _paymentRepoMock.Object,
            _receiptRepoMock.Object);

        var payment = PaymentTransaction.Create("REF_1", 20000m, "Parking", PaymentMethod.Vnpay, PaymentType.SessionFee);

        _paymentRepoMock.Setup(x => x.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _receiptRepoMock.Setup(x => x.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PaymentReceipt?)null);

        var act = () => handler.Handle(new GetReceiptByPaymentIdQuery(payment.Id), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>()
            .WithMessage(PaymentMessages.ReceiptNotFound);
    }

    [Fact]
    public async Task GetReceiptByPaymentId_WhenCompletedAndReceiptExists_ShouldReturnDto()
    {
        var handler = new GetReceiptByPaymentIdHandler(
            _paymentRepoMock.Object,
            _receiptRepoMock.Object);

        var payment = PaymentTransaction.Create("REF_2", 20000m, "Parking", PaymentMethod.Vnpay, PaymentType.SessionFee);
        payment.MarkAsSuccess("VNPAY111", "NCB", "111", "ATM", "00", DateTime.UtcNow);

        var receipt = PaymentReceipt.Create(
            "REC2026111000001",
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
            .ReturnsAsync(receipt);

        var result = await handler.Handle(new GetReceiptByPaymentIdQuery(payment.Id), CancellationToken.None);

        result.Should().NotBeNull();
        result.ReceiptNumber.Should().Be("REC2026111000001");
        result.Amount.Should().Be(20000m);
    }

    [Fact]
    public async Task GetVatInvoiceByPaymentId_WhenNotFound_ShouldReturnNull()
    {
        var handler = new GetVatInvoiceByPaymentIdHandler(_vatInvoiceRepoMock.Object);

        var paymentId = Guid.NewGuid();
        _vatInvoiceRepoMock.Setup(x => x.GetByPaymentIdAsync(paymentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((VatInvoice?)null);

        var result = await handler.Handle(new GetVatInvoiceByPaymentIdQuery(paymentId), CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetVatInvoiceHtmlByPaymentId_WhenInvoiceFound_ShouldReturnHtmlAndAuditView()
    {
        var handler = new GetVatInvoiceHtmlByPaymentIdHandler(
            _paymentRepoMock.Object,
            _vatInvoiceRepoMock.Object,
            _invoiceHtmlRendererMock.Object,
            _auditRepoMock.Object,
            _uowMock.Object,
            NullLogger<GetVatInvoiceHtmlByPaymentIdHandler>.Instance);

        var payment = PaymentTransaction.Create("REF_3", 100000m, "Parking", PaymentMethod.PayOs, PaymentType.MonthlySubscription);
        payment.MarkAsSuccess("PAYOS222", "0000", "222", "VietQR", "00", DateTime.UtcNow);

        var invoice = VatInvoice.Create(
            "0000003",
            "1C26TMM",
            payment.Id,
            null,
            null,
            "CÔNG TY CỔ PHẦN SMART PARKING VIỆT NAM",
            "0318999888",
            "Khu CNC TP. HCM",
            "1900 8888",
            "CTY XYZ",
            "0319998888",
            "789 CMT8",
            "xyz@test.com",
            null,
            100000m,
            0.08m,
            "Một trăm nghìn đồng chẵn.");

        _vatInvoiceRepoMock.Setup(x => x.GetByPaymentIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(invoice);
        _paymentRepoMock.Setup(x => x.GetByIdAsync(payment.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        _invoiceHtmlRendererMock.Setup(x => x.RenderVatInvoiceHtml(invoice, payment))
            .Returns("<html>Official VAT Invoice</html>");

        var html = await handler.Handle(new GetVatInvoiceHtmlByPaymentIdQuery(payment.Id), CancellationToken.None);

        html.Should().Be("<html>Official VAT Invoice</html>");
        _auditRepoMock.Verify(x => x.AddAsync(It.Is<InvoiceAuditLog>(a => a.Action == InvoiceAuditAction.ViewInvoiceHtml), It.IsAny<CancellationToken>()), Times.Once);
        _uowMock.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetInvoiceAuditLogs_ShouldReturnPagedResults()
    {
        var handler = new GetInvoiceAuditLogsHandler(_auditRepoMock.Object);

        var paymentId = Guid.NewGuid();
        var logs = new List<InvoiceAuditLog>
        {
            InvoiceAuditLog.Record(InvoiceAuditAction.CreateReceipt, null, paymentId, null, null, null, null, "Created receipt"),
            InvoiceAuditLog.Record(InvoiceAuditAction.IssueVatInvoice, Guid.NewGuid(), paymentId, null, null, null, null, "Issued invoice")
        };

        _auditRepoMock.Setup(x => x.GetPagedAsync(paymentId, null, null, 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync((logs, 2));

        var query = new GetInvoiceAuditLogsQuery(paymentId, null, null, 1, 20);
        var result = await handler.Handle(query, CancellationToken.None);

        result.Should().NotBeNull();
        result.TotalCount.Should().Be(2);
        result.Items.Should().HaveCount(2);
        result.Items[0].Action.Should().Be(InvoiceAuditAction.CreateReceipt);
    }
}
