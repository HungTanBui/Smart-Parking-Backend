using System.Text;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Infrastructure.Common;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Renderer for official electronic VAT Invoices (Corporate A4 Circular 78 layout and simplified Retail/Individual layout)
/// with 10% VAT breakdown and Vietnam timezone formatting.
/// </summary>
public class VatInvoiceHtmlRenderer : IVatInvoiceHtmlRenderer
{
    /// <summary>
    /// Renders an electronic VAT invoice HTML document tailored to <see cref="VatInvoice.InvoiceType"/>.
    /// Does not include internal <c>OrderReferenceId</c> so only <c>InvoiceNumber</c> is shown as requested.
    /// </summary>
    /// <param name="invoice">Issued VAT invoice entity.</param>
    /// <param name="transaction">Underlying payment transaction.</param>
    /// <returns>Self-contained printable HTML document.</returns>
    public string RenderVatInvoiceHtml(VatInvoice invoice, PaymentTransaction transaction)
    {
        var invoiceDate = VietnamTimeZone.ToVietnamTime(invoice.IssuedAtUtc);
        var dateFormatted = $"Ngày {invoiceDate.Day:00} tháng {invoiceDate.Month:00} năm {invoiceDate.Year}";
        var vatRatePercentage = (int)Math.Round(invoice.VatRate * 100);
        var isIndividual = invoice.InvoiceType == InvoiceType.Individual;

        var statusBadge = invoice.Status switch
        {
            VatInvoiceStatus.Issued => "<span style=\"color:#059669;font-weight:700;\">&#10004; HÓA ĐƠN GỐC (HỢP LỆ)</span>",
            VatInvoiceStatus.Cancelled => "<span style=\"color:#dc2626;font-weight:700;\">&#10006; HÓA ĐƠN ĐÃ BỊ HỦY</span>",
            _ => "<span style=\"color:#d97706;font-weight:700;\">DỰ THẢO (DRAFT)</span>"
        };

        var preTaxFormatted = $"{invoice.PreTaxAmount:N0}";
        var vatFormatted = $"{invoice.VatAmount:N0}";
        var totalFormatted = $"{invoice.TotalAmount:N0}";
        var serviceTitle = ResolveServiceTitle(transaction.PaymentType);

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"vi\">");
        sb.AppendLine("<head>");
        sb.AppendLine("  <meta charset=\"UTF-8\">");
        sb.AppendLine("  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">");
        sb.AppendLine($"  <title>Hóa đơn GTGT #{EscapeHtml(invoice.InvoiceNumber)} - Ký hiệu {EscapeHtml(invoice.InvoiceSerial)}</title>");
        sb.AppendLine("  <style>");
        sb.AppendLine("    * { box-sizing: border-box; margin: 0; padding: 0; }");
        sb.AppendLine("    body { font-family: 'Times New Roman', Times, serif, -apple-system; background-color: #f1f5f9; color: #1e293b; padding: 24px 12px; font-size: 14px; line-height: 1.5; }");
        sb.AppendLine("    .invoice-wrapper { max-width: 800px; margin: 0 auto; background: #ffffff; padding: 36px 44px; border: 2px solid #1e3a8a; border-radius: 8px; box-shadow: 0 4px 16px rgba(0,0,0,0.06); position: relative; }");
        sb.AppendLine("    .national-header { text-align: center; margin-bottom: 16px; }");
        sb.AppendLine("    .national-title { font-size: 15px; font-weight: 700; text-transform: uppercase; letter-spacing: 0.5px; color: #0f172a; }");
        sb.AppendLine("    .national-subtitle { font-size: 14px; font-style: italic; color: #334155; margin-top: 2px; }");
        sb.AppendLine("    .national-line { width: 140px; height: 1px; background-color: #334155; margin: 6px auto 0; }");
        sb.AppendLine("    .serial-box { text-align: right; font-size: 13px; line-height: 1.7; margin-bottom: 14px; }");
        sb.AppendLine("    .serial-box strong { color: #1e3a8a; }");
        sb.AppendLine("    .invoice-title-block { text-align: center; margin: 16px 0 20px; }");
        sb.AppendLine("    .invoice-main-title { font-size: 22px; font-weight: 800; color: #1e3a8a; text-transform: uppercase; letter-spacing: 0.5px; }");
        sb.AppendLine("    .invoice-sub-title { font-size: 13px; font-style: italic; color: #64748b; margin-top: 3px; }");
        sb.AppendLine("    .invoice-date { font-size: 13px; font-style: italic; color: #475569; margin-top: 4px; }");
        sb.AppendLine("    .section-box { border-top: 1px solid #cbd5e1; padding-top: 10px; margin-top: 12px; }");
        sb.AppendLine("    .section-title { font-weight: 700; color: #1e3a8a; text-transform: uppercase; font-size: 13px; margin-bottom: 6px; letter-spacing: 0.3px; }");
        sb.AppendLine("    .info-line { display: flex; margin-bottom: 5px; font-size: 13px; }");
        sb.AppendLine("    .info-label { width: 205px; flex-shrink: 0; color: #475569; }");
        sb.AppendLine("    .info-val { flex-grow: 1; font-weight: 600; color: #0f172a; }");
        sb.AppendLine("    table.goods-table { width: 100%; border-collapse: collapse; margin-top: 16px; margin-bottom: 14px; }");
        sb.AppendLine("    table.goods-table th, table.goods-table td { border: 1px solid #475569; padding: 8px 10px; font-size: 13px; }");
        sb.AppendLine("    table.goods-table th { background-color: #f8fafc; text-align: center; font-weight: 700; color: #0f172a; }");
        sb.AppendLine("    .text-center { text-align: center; }");
        sb.AppendLine("    .text-right { text-align: right; }");
        sb.AppendLine("    .calc-row td { padding: 6px 10px; }");
        sb.AppendLine("    .signature-container { display: flex; justify-content: space-between; margin-top: 26px; text-align: center; }");
        sb.AppendLine("    .sig-block { width: 46%; }");
        sb.AppendLine("    .sig-title { font-weight: 700; text-transform: uppercase; font-size: 13px; color: #0f172a; }");
        sb.AppendLine("    .sig-hint { font-size: 12px; font-style: italic; color: #64748b; margin-top: 3px; }");
        sb.AppendLine("    .digital-signature-stamp { margin-top: 14px; border: 2px dashed #059669; padding: 10px 12px; border-radius: 6px; background: #ecfdf5; text-align: left; font-size: 12px; line-height: 1.5; color: #065f46; }");
        sb.AppendLine("    .no-print-toolbar { text-align: center; margin-bottom: 18px; }");
        sb.AppendLine("    .btn-action { background-color: #1e3a8a; color: #ffffff; border: none; padding: 9px 22px; border-radius: 6px; font-size: 13px; font-weight: 600; cursor: pointer; text-decoration: none; display: inline-block; }");
        sb.AppendLine("    .btn-action:hover { background-color: #1e40af; }");
        sb.AppendLine("    .gov-footer { margin-top: 24px; padding-top: 12px; border-top: 1px dashed #cbd5e1; font-size: 11px; color: #64748b; text-align: center; }");
        sb.AppendLine("    @media print {");
        sb.AppendLine("      body { background: transparent; padding: 0; }");
        sb.AppendLine("      .invoice-wrapper { border: 1px solid #000; box-shadow: none; padding: 15mm 12mm; max-width: 100%; width: 100%; border-radius: 0; }");
        sb.AppendLine("      .no-print-toolbar { display: none; }");
        sb.AppendLine("    }");
        sb.AppendLine("  </style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        sb.AppendLine("  <div class=\"no-print-toolbar\">");
        sb.AppendLine("    <button class=\"btn-action\" onclick=\"window.print()\">&#128424; In Hóa Đơn (Print / Lưu PDF)</button>");
        sb.AppendLine("  </div>");
        sb.AppendLine("  <div class=\"invoice-wrapper\">");
        sb.AppendLine("    <div class=\"national-header\">");
        sb.AppendLine("      <div class=\"national-title\">CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM</div>");
        sb.AppendLine("      <div class=\"national-subtitle\">Độc lập - Tự do - Hạnh phúc</div>");
        sb.AppendLine("      <div class=\"national-line\"></div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"serial-box\">");
        sb.AppendLine($"      <div>Mẫu số - Ký hiệu (Serial): <strong>{EscapeHtml(invoice.InvoiceSerial)}</strong></div>");
        sb.AppendLine($"      <div>Invoice No.: <strong style=\"font-size:16px;color:#dc2626;\">{EscapeHtml(invoice.InvoiceNumber)}</strong></div>");
        sb.AppendLine($"      <div>Phân loại: <strong>{(isIndividual ? "Khách lẻ (Cá nhân)" : "Doanh nghiệp (Công ty)")}</strong></div>");
        sb.AppendLine($"      <div>Trạng thái: {statusBadge}</div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"invoice-title-block\">");
        sb.AppendLine($"      <div class=\"invoice-main-title\">{(isIndividual ? "PHIẾU HÓA ĐƠN GIÁ TRỊ GIA TĂNG (KHÁCH LẺ)" : "HÓA ĐƠN GIÁ TRỊ GIA TĂNG")}</div>");
        sb.AppendLine("      <div class=\"invoice-sub-title\">(Bản thể hiện của hóa đơn điện tử - VAT INVOICE)</div>");
        sb.AppendLine($"      <div class=\"invoice-date\">{dateFormatted}</div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"section-box\">");
        sb.AppendLine("      <div class=\"section-title\">ĐƠN VỊ BÁN HÀNG (SELLER)</div>");
        sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Tên đơn vị bán:</span><span class=\"info-val\">{EscapeHtml(invoice.SellerName)}</span></div>");
        sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Mã số thuế (Tax Code):</span><span class=\"info-val\">{EscapeHtml(invoice.SellerTaxCode)}</span></div>");
        sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Địa chỉ:</span><span class=\"info-val\">{EscapeHtml(invoice.SellerAddress)}</span></div>");
        sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Điện thoại liên hệ:</span><span class=\"info-val\">{EscapeHtml(invoice.SellerPhone)}</span></div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"section-box\">");
        sb.AppendLine("      <div class=\"section-title\">NGƯỜI MUA HÀNG (BUYER)</div>");

        if (isIndividual)
        {
            var buyerDisplay = string.IsNullOrWhiteSpace(invoice.BuyerName) ? "Khách lẻ" : invoice.BuyerName;
            sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Họ tên người mua:</span><span class=\"info-val\">{EscapeHtml(buyerDisplay)}</span></div>");
            sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Số điện thoại:</span><span class=\"info-val\">{EscapeHtml(invoice.BuyerPhone)}</span></div>");
            sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Email nhận hóa đơn:</span><span class=\"info-val\">{EscapeHtml(invoice.BuyerEmail)}</span></div>");
            if (!string.IsNullOrWhiteSpace(invoice.BuyerCitizenId))
            {
                sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Số CCCD (Công tác phí):</span><span class=\"info-val\">{EscapeHtml(invoice.BuyerCitizenId)}</span></div>");
            }
        }
        else
        {
            sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Tên đơn vị:</span><span class=\"info-val\">{EscapeHtml(invoice.BuyerCompanyName)}</span></div>");
            sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Mã số thuế (Tax Code):</span><span class=\"info-val\">{EscapeHtml(invoice.BuyerTaxCode)}</span></div>");
            sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Địa chỉ trụ sở:</span><span class=\"info-val\">{EscapeHtml(invoice.BuyerAddress)}</span></div>");
            sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Email nhận hóa đơn:</span><span class=\"info-val\">{EscapeHtml(invoice.BuyerEmail)}</span></div>");
            if (!string.IsNullOrWhiteSpace(invoice.BuyerName))
            {
                sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Người mua / Đại diện:</span><span class=\"info-val\">{EscapeHtml(invoice.BuyerName)}</span></div>");
            }
            if (!string.IsNullOrWhiteSpace(invoice.BuyerPhone))
            {
                sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Số điện thoại:</span><span class=\"info-val\">{EscapeHtml(invoice.BuyerPhone)}</span></div>");
            }
        }

        sb.AppendLine($"      <div class=\"info-line\"><span class=\"info-label\">Hình thức thanh toán:</span><span class=\"info-val\">{EscapeHtml(transaction.PaymentMethod.ToString())} (TM/CK)</span></div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <table class=\"goods-table\">");
        sb.AppendLine("      <thead>");
        sb.AppendLine("        <tr>");
        sb.AppendLine("          <th style=\"width: 40px;\">STT</th>");
        sb.AppendLine("          <th>Tên hàng hóa, dịch vụ</th>");
        sb.AppendLine("          <th style=\"width: 65px;\">ĐVT</th>");
        sb.AppendLine("          <th style=\"width: 65px;\">Số lượng</th>");
        sb.AppendLine("          <th style=\"width: 110px;\">Đơn giá</th>");
        sb.AppendLine("          <th style=\"width: 120px;\">Thành tiền</th>");
        sb.AppendLine("        </tr>");
        sb.AppendLine("      </thead>");
        sb.AppendLine("      <tbody>");
        sb.AppendLine("        <tr>");
        sb.AppendLine("          <td class=\"text-center\">1</td>");
        sb.AppendLine($"          <td>{EscapeHtml(serviceTitle)} (Invoice No.: {EscapeHtml(invoice.InvoiceNumber)})</td>");
        sb.AppendLine("          <td class=\"text-center\">Lần</td>");
        sb.AppendLine("          <td class=\"text-center\">1</td>");
        sb.AppendLine($"          <td class=\"text-right\">{preTaxFormatted}</td>");
        sb.AppendLine($"          <td class=\"text-right\">{preTaxFormatted}</td>");
        sb.AppendLine("        </tr>");
        sb.AppendLine("        <tr class=\"calc-row\">");
        sb.AppendLine("          <td colspan=\"5\" style=\"font-weight:700;\">Tiền trước thuế (Cộng tiền hàng chưa có thuế GTGT):</td>");
        sb.AppendLine($"          <td class=\"text-right\" style=\"font-weight:700;\">{preTaxFormatted} đ</td>");
        sb.AppendLine("        </tr>");
        sb.AppendLine("        <tr class=\"calc-row\">");
        sb.AppendLine($"          <td colspan=\"3\" style=\"font-weight:700;\">Thuế suất GTGT: {vatRatePercentage}%</td>");
        sb.AppendLine("          <td colspan=\"2\" style=\"font-weight:700;text-align:right;\">Tiền thuế GTGT:</td>");
        sb.AppendLine($"          <td class=\"text-right\" style=\"font-weight:700;\">{vatFormatted} đ</td>");
        sb.AppendLine("        </tr>");
        sb.AppendLine("        <tr class=\"calc-row\" style=\"background-color:#f8fafc;\">");
        sb.AppendLine("          <td colspan=\"5\" style=\"font-size:14px;font-weight:800;color:#1e3a8a;\">TỔNG CỘNG TIỀN THANH TOÁN:</td>");
        sb.AppendLine($"          <td class=\"text-right\" style=\"font-size:15px;font-weight:800;color:#dc2626;\">{totalFormatted} đ</td>");
        sb.AppendLine("        </tr>");
        sb.AppendLine("      </tbody>");
        sb.AppendLine("    </table>");
        sb.AppendLine($"    <div style=\"margin: 10px 0 16px; font-style: italic; font-size: 13px;\">Số tiền viết bằng chữ: <strong style=\"color:#0f172a;\">{EscapeHtml(invoice.AmountInWords)}</strong></div>");
        sb.AppendLine("    <div class=\"signature-container\">");
        sb.AppendLine("      <div class=\"sig-block\">");
        sb.AppendLine("        <div class=\"sig-title\">NGƯỜI MUA HÀNG</div>");
        sb.AppendLine("        <div class=\"sig-hint\">(Ký, ghi rõ họ tên)</div>");
        sb.AppendLine("      </div>");
        sb.AppendLine("      <div class=\"sig-block\">");
        sb.AppendLine("        <div class=\"sig-title\">NGƯỜI BÁN HÀNG</div>");
        sb.AppendLine("        <div class=\"sig-hint\">(Ký điện tử, đóng dấu)</div>");
        sb.AppendLine("        <div class=\"digital-signature-stamp\">");
        sb.AppendLine("          <div style=\"font-weight:700;margin-bottom:3px;\">&#10004; Signature Valid</div>");
        sb.AppendLine($"          <div>Ký bởi: <strong>{EscapeHtml(invoice.SellerName)}</strong></div>");
        sb.AppendLine($"          <div>Ngày ký: {invoiceDate:dd/MM/yyyy HH:mm:ss}</div>");
        sb.AppendLine("          <div style=\"font-size:11px;color:#047857;margin-top:2px;\">Chứng thư số điện tử hợp chuẩn Nghị định 123/2020/NĐ-CP</div>");
        sb.AppendLine("        </div>");
        sb.AppendLine("      </div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"gov-footer\">");
        sb.AppendLine("      Hóa đơn điện tử được khởi tạo và phát hành hợp lệ theo Nghị định 123/2020/NĐ-CP &amp; Thông tư 78/2021/TT-BTC của Bộ Tài chính.<br/>");
        sb.AppendLine("      Tra cứu trực tuyến tại: <a href=\"https://hoadondientu.gdt.gov.vn\" target=\"_blank\" style=\"color:#1e3a8a;text-decoration:none;\">https://hoadondientu.gdt.gov.vn</a>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </div>");
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");

        return sb.ToString();
    }

    private static string ResolveServiceTitle(PaymentType paymentType) => paymentType switch
    {
        PaymentType.BookingDeposit => "Dịch vụ đặt trước chỗ đỗ xe thông minh Smart Parking",
        PaymentType.MonthlySubscription => "Dịch vụ vé tháng gửi xe Smart Parking",
        PaymentType.DebtSettlement => "Dịch vụ thanh toán công nợ gửi xe Smart Parking",
        _ => "Dịch vụ đỗ xe thông minh Smart Parking"
    };

    private static string EscapeHtml(string? input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        return input
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;");
    }
}
