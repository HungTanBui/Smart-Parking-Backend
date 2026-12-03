using System.Text;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Infrastructure.Common;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Renderer for printable 80mm thermal and screen/email-optimized payment receipts.
/// Displays 10% VAT breakdown on service payments and omits VAT for wallet top-ups.
/// </summary>
public class ReceiptHtmlRenderer : IReceiptHtmlRenderer
{
    private readonly INumberToWordsConverter _wordsConverter;

    /// <summary>
    /// Initializes a new instance of <see cref="ReceiptHtmlRenderer"/>.
    /// </summary>
    /// <param name="wordsConverter">Converter for rendering VND totals in Vietnamese words.</param>
    public ReceiptHtmlRenderer(INumberToWordsConverter wordsConverter)
    {
        _wordsConverter = wordsConverter;
    }

    /// <summary>
    /// Renders an 80mm thermal receipt HTML document with Vietnam timezone formatting
    /// and a 3-line VAT breakdown for non-topup service transactions.
    /// </summary>
    /// <param name="receipt">Issued payment receipt entity.</param>
    /// <param name="transaction">Associated payment transaction.</param>
    /// <returns>Self-contained printable HTML document.</returns>
    public string RenderReceiptHtml(PaymentReceipt receipt, PaymentTransaction transaction)
    {
        var isSuccess = receipt.Status == ReceiptStatus.Issued;
        var statusLabel = isSuccess ? "ĐÃ THANH TOÁN THÀNH CÔNG" : "BIÊN NHẬN ĐÃ BỊ HỦY";
        var statusColor = isSuccess ? "#059669" : "#dc2626";
        var statusBg = isSuccess ? "#ecfdf5" : "#fef2f2";
        var statusBorder = isSuccess ? "#a7f3d0" : "#fecaca";

        var amountWords = _wordsConverter.ConvertToVietnameseWords(receipt.Amount);
        var issuedTime = VietnamTimeZone.ToVietnamTime(receipt.IssuedAtUtc).ToString("dd/MM/yyyy HH:mm:ss");
        var preTaxFormatted = $"{receipt.PreTaxAmount:N0} đ";
        var vatFormatted = $"{receipt.VatAmount:N0} đ";
        var amountFormatted = $"{receipt.Amount:N0} đ";
        var vatPercentage = (int)Math.Round(receipt.VatRate * 100);
        var hasVatBreakdown = receipt.PaymentType != PaymentType.WalletTopup && receipt.VatRate > 0m;

        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang=\"vi\">");
        sb.AppendLine("<head>");
        sb.AppendLine("  <meta charset=\"UTF-8\">");
        sb.AppendLine("  <meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">");
        sb.AppendLine($"  <title>Biên nhận thanh toán #{EscapeHtml(receipt.ReceiptNumber)}</title>");
        sb.AppendLine("  <style>");
        sb.AppendLine("    * { box-sizing: border-box; margin: 0; padding: 0; }");
        sb.AppendLine("    body { font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; background-color: #f1f5f9; color: #1e293b; padding: 24px 12px; }");
        sb.AppendLine("    .receipt-container { max-width: 480px; margin: 0 auto; background: #ffffff; border-radius: 16px; box-shadow: 0 4px 20px rgba(0,0,0,0.06); padding: 28px 24px; border: 1px solid #e2e8f0; }");
        sb.AppendLine("    .header { text-align: center; border-bottom: 1px solid #f1f5f9; padding-bottom: 20px; margin-bottom: 20px; }");
        sb.AppendLine("    .brand-tag { font-size: 11px; font-weight: 700; text-transform: uppercase; letter-spacing: 1.5px; color: #059669; margin-bottom: 4px; }");
        sb.AppendLine("    .header h1 { font-size: 22px; font-weight: 800; color: #0f172a; margin-bottom: 2px; letter-spacing: -0.3px; }");
        sb.AppendLine("    .header p { font-size: 12px; color: #64748b; }");
        sb.AppendLine($"    .badge {{ display: inline-flex; align-items: center; gap: 4px; margin-top: 12px; padding: 6px 16px; border-radius: 9999px; font-size: 12px; font-weight: 700; color: {statusColor}; background-color: {statusBg}; border: 1px solid {statusBorder}; }}");
        sb.AppendLine("    .amount-card { background: linear-gradient(135deg, #f0fdf4 0%, #ecfdf5 100%); border: 1px solid #d1fae5; border-radius: 12px; padding: 18px; text-align: center; margin-bottom: 18px; }");
        sb.AppendLine("    .amount-label { font-size: 11px; font-weight: 600; text-transform: uppercase; color: #047857; letter-spacing: 0.5px; margin-bottom: 4px; }");
        sb.AppendLine("    .amount-value { font-size: 30px; font-weight: 800; color: #065f46; letter-spacing: -0.5px; }");
        sb.AppendLine("    .amount-words { font-size: 12px; font-style: italic; color: #047857; margin-top: 6px; }");
        sb.AppendLine("    .vat-box { background: #f8fafc; border: 1px solid #e2e8f0; border-radius: 10px; padding: 12px 14px; margin-bottom: 18px; }");
        sb.AppendLine("    .vat-row { display: flex; justify-content: space-between; font-size: 13px; padding: 4px 0; color: #475569; }");
        sb.AppendLine("    .vat-row.total { border-top: 1px dashed #cbd5e1; margin-top: 4px; padding-top: 7px; font-weight: 700; color: #0f172a; }");
        sb.AppendLine("    .info-group { margin-bottom: 20px; }");
        sb.AppendLine("    .info-row { display: flex; justify-content: space-between; align-items: center; font-size: 13px; padding: 7px 0; border-bottom: 1px solid #f8fafc; }");
        sb.AppendLine("    .info-label { color: #64748b; font-weight: 500; }");
        sb.AppendLine("    .info-value { font-weight: 600; color: #0f172a; text-align: right; word-break: break-all; }");
        sb.AppendLine("    .highlight-box { background: #f8fafc; border-radius: 10px; padding: 12px 14px; margin-bottom: 20px; font-size: 12px; color: #475569; line-height: 1.5; border-left: 3px solid #059669; }");
        sb.AppendLine("    .footer { text-align: center; font-size: 11px; color: #94a3b8; line-height: 1.6; border-top: 1px solid #f1f5f9; padding-top: 16px; margin-top: 16px; }");
        sb.AppendLine("    .no-print { margin-top: 20px; text-align: center; }");
        sb.AppendLine("    .btn-print { background-color: #059669; color: #ffffff; border: none; padding: 10px 24px; border-radius: 8px; font-size: 13px; font-weight: 600; cursor: pointer; transition: background-color 0.2s; text-decoration: none; display: inline-block; }");
        sb.AppendLine("    .btn-print:hover { background-color: #047857; }");
        sb.AppendLine("    @media print {");
        sb.AppendLine("      body { background: transparent; padding: 0; }");
        sb.AppendLine("      .receipt-container { width: 80mm; max-width: 80mm; box-shadow: none; border: none; padding: 4mm; margin: 0; }");
        sb.AppendLine("      .no-print { display: none; }");
        sb.AppendLine("    }");
        sb.AppendLine("  </style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        sb.AppendLine("  <div class=\"receipt-container\">");
        sb.AppendLine("    <div class=\"header\">");
        sb.AppendLine("      <div class=\"brand-tag\">SPACEIN SMART PARKING</div>");
        sb.AppendLine("      <h1>SMART PARKING</h1>");
        sb.AppendLine("      <p>HỆ THỐNG QUẢN LÝ BÃI ĐỖ XE THÔNG MINH</p>");
        sb.AppendLine($"      <div class=\"badge\">&#10004; {statusLabel}</div>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"amount-card\">");
        sb.AppendLine($"      <div class=\"amount-label\">{(hasVatBreakdown ? "TỔNG CỘNG (ĐÃ BAO GỒM VAT)" : "SỐ TIỀN NẠP VÍ THÀNH CÔNG")}</div>");
        sb.AppendLine($"      <div class=\"amount-value\">{amountFormatted}</div>");
        sb.AppendLine($"      <div class=\"amount-words\">Bằng chữ: {EscapeHtml(amountWords)}</div>");
        sb.AppendLine("    </div>");

        if (hasVatBreakdown)
        {
            sb.AppendLine("    <div class=\"vat-box\">");
            sb.AppendLine($"      <div class=\"vat-row\"><span>Tiền trước thuế:</span><span>{preTaxFormatted}</span></div>");
            sb.AppendLine($"      <div class=\"vat-row\"><span>Thuế VAT ({vatPercentage}%):</span><span>{vatFormatted}</span></div>");
            sb.AppendLine($"      <div class=\"vat-row total\"><span>Tổng cộng:</span><span>{amountFormatted}</span></div>");
            sb.AppendLine("    </div>");
        }

        sb.AppendLine("    <div class=\"info-group\">");
        sb.AppendLine($"      <div class=\"info-row\"><span class=\"info-label\">Số biên nhận:</span><span class=\"info-value\">{EscapeHtml(receipt.ReceiptNumber)}</span></div>");
        sb.AppendLine($"      <div class=\"info-row\"><span class=\"info-label\">Thời gian:</span><span class=\"info-value\">{issuedTime}</span></div>");
        sb.AppendLine($"      <div class=\"info-row\"><span class=\"info-label\">Mã đơn hàng:</span><span class=\"info-value\">{EscapeHtml(receipt.OrderReferenceId)}</span></div>");
        sb.AppendLine($"      <div class=\"info-row\"><span class=\"info-label\">Mã giao dịch:</span><span class=\"info-value\">{receipt.PaymentId}</span></div>");
        sb.AppendLine($"      <div class=\"info-row\"><span class=\"info-label\">Loại giao dịch:</span><span class=\"info-value\">{EscapeHtml(receipt.PaymentType.ToString())}</span></div>");
        sb.AppendLine($"      <div class=\"info-row\"><span class=\"info-label\">Phương thức:</span><span class=\"info-value\">{EscapeHtml(receipt.PaymentMethod.ToString())}</span></div>");
        if (!string.IsNullOrWhiteSpace(receipt.ParkingLotName))
        {
            sb.AppendLine($"      <div class=\"info-row\"><span class=\"info-label\">Bãi đỗ xe:</span><span class=\"info-value\">{EscapeHtml(receipt.ParkingLotName)}</span></div>");
        }
        if (!string.IsNullOrWhiteSpace(receipt.LicensePlate))
        {
            sb.AppendLine($"      <div class=\"info-row\"><span class=\"info-label\">Biển số xe:</span><span class=\"info-value\">{EscapeHtml(receipt.LicensePlate)}</span></div>");
        }
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"highlight-box\">");
        sb.AppendLine(hasVatBreakdown
            ? "      Biên nhận điện tử có giá trị tra cứu và xác thực giao dịch trên toàn hệ thống SpaceIn. Quý khách có thể yêu cầu xuất Hóa đơn GTGT điện tử trực tiếp trên ứng dụng."
            : "      Giao dịch nạp tiền vào ví SPACEIN PAY thành công. Tiền nạp vào ví là khoản trả trước, không áp dụng thuế VAT.");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"footer\">");
        sb.AppendLine("      <p>Cảm ơn quý khách đã tin dùng Smart Parking!</p>");
        sb.AppendLine("      <p>Hotline hỗ trợ: 1900 8888 | Email: support@smartparking.vn</p>");
        sb.AppendLine("    </div>");
        sb.AppendLine("    <div class=\"no-print\">");
        sb.AppendLine("      <button class=\"btn-print\" onclick=\"window.print()\">&#128424; In biên nhận (Print)</button>");
        sb.AppendLine("    </div>");
        sb.AppendLine("  </div>");
        sb.AppendLine("</body>");
        sb.AppendLine("</html>");

        return sb.ToString();
    }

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
