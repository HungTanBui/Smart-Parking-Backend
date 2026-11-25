using FluentAssertions;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Infrastructure.Services;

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
    public void RenderReceiptHtml_ForServicePayment_ShouldContainTenPercentVatBreakdown()
    {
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

        var html = _receiptRenderer.RenderReceiptHtml(receipt, payment);

        html.Should().NotBeNullOrWhiteSpace();
        html.Should().Contain("SMART PARKING");
        html.Should().Contain("REC2026111000001");
        html.Should().Contain("Tiền trước thuế");
        html.Should().Contain("45,455 đ");
        html.Should().Contain("Thuế VAT (10%)");
        html.Should().Contain("4,545 đ");
        html.Should().Contain("Tổng cộng");
        html.Should().Contain("50,000 đ");
        html.Should().Contain("ĐÃ THANH TOÁN THÀNH CÔNG");
        html.Should().Contain("SESSION_123");
        html.Should().Contain("80mm");
    }

    [Fact]
    public void RenderReceiptHtml_ForWalletTopup_ShouldOmitVatBreakdown()
    {
        var payment = PaymentTransaction.Create(
            "REF_TOPUP_001",
            100000m,
            "Nap tien vi",
            PaymentMethod.PayOs,
            PaymentType.WalletTopup,
            "WALLET_TOPUP");

        var receipt = PaymentReceipt.Create(
            "REC2026112000002",
            payment.Id,
            payment.OrderReferenceId,
            Guid.NewGuid(),
            "Nguyen Van Topup",
            null,
            100000m,
            PaymentMethod.PayOs,
            PaymentType.WalletTopup);

        var html = _receiptRenderer.RenderReceiptHtml(receipt, payment);

        html.Should().Contain("SỐ TIỀN NẠP VÍ THÀNH CÔNG");
        html.Should().Contain("100,000 đ");
        html.Should().Contain("không áp dụng thuế VAT");
        html.Should().NotContain("Tiền trước thuế");
        html.Should().NotContain("Thuế VAT (10%)");
    }

    [Fact]
    public void RenderReceiptHtml_ShouldFormatTimestampInVietnamTimeZone()
    {
        var payment = PaymentTransaction.Create("REF_TZ", 20000m, "Parking", PaymentMethod.Vnpay, PaymentType.SessionFee);
        var receipt = PaymentReceipt.Create("REC_TZ", payment.Id, null, null, null, null, 20000m, PaymentMethod.Vnpay, PaymentType.SessionFee);

        // 2026-11-20 18:00:00 UTC -> 2026-11-21 01:00:00 in Asia/Ho_Chi_Minh (UTC+7)
        typeof(PaymentReceipt).GetProperty("IssuedAtUtc")!.SetValue(receipt, new DateTime(2026, 11, 20, 18, 0, 0, DateTimeKind.Utc));

        var html = _receiptRenderer.RenderReceiptHtml(receipt, payment);

        html.Should().Contain("21/11/2026 01:00:00");
    }

    [Fact]
    public void RenderVatInvoiceHtml_Corporate_ShouldContainTenPercentVatAndOmitOrderReferenceId()
    {
        var payment = PaymentTransaction.Create(
            "REF_TEST_002",
            110000m,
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
            110000m,
            0.10m,
            "Một trăm mười nghìn đồng chẵn.",
            InvoiceType.Corporate);

        var html = _invoiceRenderer.RenderVatInvoiceHtml(invoice, payment);

        html.Should().Contain("HÓA ĐƠN GIÁ TRỊ GIA TĂNG");
        html.Should().Contain("Invoice No.");
        html.Should().Contain("0000001");
        html.Should().Contain("1C26TMM");
        html.Should().Contain("CÔNG TY TNHH CÔNG NGHỆ ALPHA");
        html.Should().Contain("0312345678");
        html.Should().Contain("100,000 đ");
        html.Should().Contain("Thuế suất GTGT: 10%");
        html.Should().Contain("10,000 đ");
        html.Should().Contain("110,000 đ");
        html.Should().Contain("Signature Valid");
        html.Should().NotContain("SUB_999");
        html.Should().NotContain("Mã tham chiếu");
    }

    [Fact]
    public void RenderVatInvoiceHtml_Individual_ShouldRenderSimplifiedBuyerAndOmitTaxCodeAddressAndReference()
    {
        var payment = PaymentTransaction.Create(
            "REF_TEST_IND",
            55000m,
            "Phi gui xe",
            PaymentMethod.Vnpay,
            PaymentType.SessionFee,
            "ORDER_IND_ONLY");

        var invoice = VatInvoice.Create(
            "0000042",
            "1C26TML",
            payment.Id,
            null,
            null,
            "CÔNG TY CỔ PHẦN SMART PARKING VIỆT NAM",
            "0318999888",
            "Khu Công Nghệ Cao, TP. Thủ Đức",
            "1900 8888",
            null,
            null,
            null,
            "khachle@example.com",
            "Lê Văn Khách",
            55000m,
            0.10m,
            "Năm mươi lăm nghìn đồng chẵn.",
            InvoiceType.Individual,
            buyerPhone: "0901234567",
            buyerCitizenId: "079099001234");

        var html = _invoiceRenderer.RenderVatInvoiceHtml(invoice, payment);

        html.Should().Contain("PHIẾU HÓA ĐƠN GIÁ TRỊ GIA TĂNG (KHÁCH LẺ)");
        html.Should().Contain("0000042");
        html.Should().Contain("1C26TML");
        html.Should().Contain("Lê Văn Khách");
        html.Should().Contain("0901234567");
        html.Should().Contain("khachle@example.com");
        html.Should().Contain("079099001234");
        html.Should().Contain("50,000 đ");
        html.Should().Contain("5,000 đ");
        html.Should().Contain("55,000 đ");
        html.Should().NotContain("ORDER_IND_ONLY");
        html.Should().NotContain("Mã tham chiếu");
        html.Should().NotContain("Địa chỉ trụ sở");
        html.Should().NotContain("Tên đơn vị:");
    }
}
