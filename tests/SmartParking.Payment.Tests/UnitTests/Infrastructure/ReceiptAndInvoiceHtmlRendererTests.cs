using FluentAssertions;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Infrastructure.Services;
using Xunit;

namespace SmartParking.Payment.Tests.UnitTests.Infrastructure;

public class ReceiptAndInvoiceHtmlRendererTests
{
    private readonly VietnameseNumberToWordsConverter _wordsConverter = new();
    private readonly ReceiptHtmlRenderer _receiptRenderer;
    private readonly VatInvoiceHtmlRenderer _invoiceRenderer = new();

    public ReceiptAndInvoiceHtmlRendererTests()
    {
        _receiptRenderer = new ReceiptHtmlRenderer(_wordsConverter);
    }

    [Fact]
    public void RenderReceiptHtml_ShouldContainEssentialDetails()
    {
        // Arrange
        var payment = PaymentTransaction.Create(
            "REF_TEST_001",
            50000m,
            "Thanh toan do xe",
            PaymentMethod.Vnpay,
            PaymentType.SessionFee,
            "SESSION_123");

        var receipt = PaymentReceipt.Create(
            "REC2026111000001",
            payment.Id,
            payment.OrderReferenceId,
            Guid.NewGuid(),
            "Nguyen Van A",
            "51A-123.45",
            50000m,
            PaymentMethod.Vnpay,
            PaymentType.SessionFee,
            "Bai do xe Landmark 81");

        // Act
        var html = _receiptRenderer.RenderReceiptHtml(receipt, payment);

        // Assert
        html.Should().NotBeNullOrWhiteSpace();
        html.Should().Contain("SMART PARKING");
        html.Should().Contain("REC2026111000001");
        html.Should().Contain("50,000 đ");
        html.Should().Contain("ĐÃ THANH TOÁN THÀNH CÔNG");
        html.Should().Contain("SESSION_123");
        html.Should().Contain("80mm");
    }

    [Fact]
    public void RenderVatInvoiceHtml_ShouldContainCircular78CompliantElements()
    {
        // Arrange
        var payment = PaymentTransaction.Create(
            "REF_TEST_002",
            108000m,
            "Phi gui xe thang",
            PaymentMethod.PayOs,
            PaymentType.MonthlySubscription,
            "SUB_999");

        var invoice = VatInvoice.Create(
            "0000001",
            "1C26TMM",
            payment.Id,
            null,
            null,
            "CÔNG TY CỔ PHẦN SMART PARKING VIỆT NAM",
            "0318999888",
            "Khu Công Nghệ Cao, TP. Thủ Đức",
            "1900 8888",
            "CÔNG TY TNHH CÔNG NGHỆ ALPHA",
            "0312345678",
            "123 Nguyễn Huệ, Quận 1, TP. HCM",
            "invoice@alpha.vn",
            "Tran Van B",
            108000m,
            0.08m,
            "Một trăm linh tám nghìn đồng chẵn.");

        // Act
        var html = _invoiceRenderer.RenderVatInvoiceHtml(invoice, payment);

        // Assert
        html.Should().NotBeNullOrWhiteSpace();
        html.Should().Contain("HÓA ĐƠN GIÁ TRỊ GIA TĂNG");
        html.Should().Contain("0000001");
        html.Should().Contain("1C26TMM");
        html.Should().Contain("CÔNG TY CỔ PHẦN SMART PARKING VIỆT NAM");
        html.Should().Contain("0318999888");
        html.Should().Contain("CÔNG TY TNHH CÔNG NGHỆ ALPHA");
        html.Should().Contain("0312345678");
        html.Should().Contain("108,000 đ");
        html.Should().Contain("Signature Valid");
    }
}
