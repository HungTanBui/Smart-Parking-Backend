using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Common;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Domain.Enums;
using SmartParking.Payment.Infrastructure.Common;
using SmartParking.Payment.Infrastructure.Configuration;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Service for emailing VAT Invoices and service receipts to customers using MailKit SMTP.
/// Supports a safe Dev Mode banner log without exposing sensitive CCCD identifiers.
/// </summary>
public class VatInvoiceEmailService : IVatInvoiceEmailService
{
    private readonly MailSettings _mailSettings;
    private readonly ILogger<VatInvoiceEmailService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="VatInvoiceEmailService"/>.
    /// </summary>
    /// <param name="mailSettings">SMTP mail configuration options.</param>
    /// <param name="logger">Logger instance.</param>
    public VatInvoiceEmailService(IOptions<MailSettings> mailSettings, ILogger<VatInvoiceEmailService> logger)
    {
        _mailSettings = mailSettings.Value;
        _logger = logger;
    }

    /// <summary>
    /// Sends an electronic VAT invoice email tailored for either Corporate or Individual recipients.
    /// </summary>
    /// <param name="invoice">Issued VAT invoice entity.</param>
    /// <param name="htmlContent">Rendered HTML invoice body.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task SendVatInvoiceEmailAsync(VatInvoice invoice, string htmlContent, CancellationToken cancellationToken = default)
    {
        var recipientDisplayName = ResolveRecipientDisplayName(invoice);
        var subject = $"[Hóa đơn GTGT #{invoice.InvoiceNumber}] Hóa đơn điện tử dịch vụ Smart Parking - Ký hiệu {invoice.InvoiceSerial}";
        var senderEmail = GetEffectiveSenderEmail();
        var senderPassword = GetEffectivePassword();
        var senderName = !string.IsNullOrWhiteSpace(_mailSettings.SenderName) ? _mailSettings.SenderName : "Smart Parking System";

        if (IsPlaceholderCredentials(senderEmail, senderPassword))
        {
            var identifierLine = invoice.InvoiceType == InvoiceType.Individual
                ? $"SĐT: {invoice.BuyerPhone}, CCCD: {PiiMasker.MaskCitizenId(invoice.BuyerCitizenId) ?? "N/A"}"
                : $"MST: {invoice.BuyerTaxCode ?? "N/A"}";

            _logger.LogWarning(
                "\n========================================================================================\n" +
                "[SMTP NOTICE - DEV MODE] Email credentials chưa được cấu hình đầy đủ trong MailSettings!\n" +
                "  Hành động: Gửi Hóa đơn GTGT điện tử ({InvoiceType})\n" +
                "  Người nhận: {BuyerEmail} ({BuyerName})\n" +
                "  Số hóa đơn: {InvoiceNumber} | Ký hiệu: {InvoiceSerial}\n" +
                "  Định danh bên mua: {BuyerIdentifier}\n" +
                "  Tiền trước thuế: {PreTaxAmount:N0} VND | VAT {VatPercent}%: {VatAmount:N0} VND | Tổng cộng: {TotalAmount:N0} VND\n" +
                "========================================================================================",
                invoice.InvoiceType, invoice.BuyerEmail, recipientDisplayName, invoice.InvoiceNumber, invoice.InvoiceSerial,
                identifierLine, invoice.PreTaxAmount, (int)Math.Round(invoice.VatRate * 100), invoice.VatAmount, invoice.TotalAmount);
            return;
        }

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, senderEmail));
            message.To.Add(new MailboxAddress(recipientDisplayName, invoice.BuyerEmail.Trim()));
            message.Subject = subject;

            var vatPercent = (int)Math.Round(invoice.VatRate * 100);
            var bodyBuilder = new BodyBuilder
            {
                TextBody =
                    $"Kính gửi Quý khách {recipientDisplayName},\n\n" +
                    $"Smart Parking xin gửi tới Quý khách Hóa đơn GTGT điện tử số {invoice.InvoiceNumber}, ký hiệu {invoice.InvoiceSerial}:\n" +
                    $"- Tiền trước thuế: {invoice.PreTaxAmount:N0} đ\n" +
                    $"- Thuế VAT ({vatPercent}%): {invoice.VatAmount:N0} đ\n" +
                    $"- Tổng cộng thanh toán: {invoice.TotalAmount:N0} đ\n\n" +
                    "Trân trọng cảm ơn!",
                HtmlBody = htmlContent
            };

            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            client.Timeout = 15000;
            client.ConfigureTls();

            var secureOption = _mailSettings.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : (_mailSettings.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto);
            await client.ConnectReliablyAsync(_mailSettings.SmtpServer, _mailSettings.Port, secureOption, cancellationToken);
            await client.AuthenticateAsync(senderEmail, senderPassword, cancellationToken);
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("Đã gửi email Hóa đơn GTGT #{InvoiceNumber} ({InvoiceType}) thành công tới {Email}",
                invoice.InvoiceNumber, invoice.InvoiceType, invoice.BuyerEmail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gửi email Hóa đơn GTGT #{InvoiceNumber} tới {Email}", invoice.InvoiceNumber, invoice.BuyerEmail);
        }
    }

    /// <summary>
    /// Sends a payment receipt email with VAT breakdown details for service payments.
    /// </summary>
    /// <param name="receipt">Issued payment receipt entity.</param>
    /// <param name="toEmail">Recipient email address.</param>
    /// <param name="htmlContent">Rendered HTML receipt body.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task SendReceiptEmailAsync(PaymentReceipt receipt, string toEmail, string htmlContent, CancellationToken cancellationToken = default)
    {
        var subject = $"[Biên nhận #{receipt.ReceiptNumber}] Biên nhận thanh toán dịch vụ Smart Parking";
        var senderEmail = GetEffectiveSenderEmail();
        var senderPassword = GetEffectivePassword();
        var senderName = !string.IsNullOrWhiteSpace(_mailSettings.SenderName) ? _mailSettings.SenderName : "Smart Parking System";

        if (IsPlaceholderCredentials(senderEmail, senderPassword))
        {
            _logger.LogWarning(
                "\n========================================================================================\n" +
                "[SMTP NOTICE - DEV MODE] Email credentials chưa được cấu hình đầy đủ trong MailSettings!\n" +
                "  Hành động: Gửi Biên nhận thanh toán (Payment Receipt)\n" +
                "  Người nhận: {Email}\n" +
                "  Số biên nhận: {ReceiptNumber}\n" +
                "  Tiền trước thuế: {PreTaxAmount:N0} VND | Thuế VAT: {VatAmount:N0} VND | Tổng tiền: {Amount:N0} VND\n" +
                "========================================================================================",
                toEmail, receipt.ReceiptNumber, receipt.PreTaxAmount, receipt.VatAmount, receipt.Amount);
            return;
        }

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, senderEmail));
            message.To.Add(new MailboxAddress(toEmail.Trim(), toEmail.Trim()));
            message.Subject = subject;

            var bodyBuilder = new BodyBuilder
            {
                TextBody = $"Smart Parking xin gửi biên nhận thanh toán số {receipt.ReceiptNumber} trị giá {receipt.Amount:N0} đ (Trước thuế: {receipt.PreTaxAmount:N0} đ, VAT: {receipt.VatAmount:N0} đ).",
                HtmlBody = htmlContent
            };

            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            client.Timeout = 15000;
            client.ConfigureTls();

            var secureOption = _mailSettings.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : (_mailSettings.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto);
            await client.ConnectReliablyAsync(_mailSettings.SmtpServer, _mailSettings.Port, secureOption, cancellationToken);
            await client.AuthenticateAsync(senderEmail, senderPassword, cancellationToken);
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("Đã gửi email Biên nhận thanh toán #{ReceiptNumber} thành công tới {Email}", receipt.ReceiptNumber, toEmail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gửi email Biên nhận #{ReceiptNumber} tới {Email}", receipt.ReceiptNumber, toEmail);
        }
    }

    private static string ResolveRecipientDisplayName(VatInvoice invoice) =>
        invoice.InvoiceType == InvoiceType.Individual
            ? (invoice.BuyerName ?? "Khách lẻ")
            : (invoice.BuyerCompanyName ?? invoice.BuyerName ?? invoice.BuyerEmail);

    private string GetEffectiveSenderEmail()
    {
        if (!string.IsNullOrWhiteSpace(_mailSettings.SenderEmail) && !IsPlaceholderCredentials(_mailSettings.SenderEmail, "valid-temp"))
            return _mailSettings.SenderEmail.Trim();

        var env = Environment.GetEnvironmentVariable("MAIL_SENDER_EMAIL")
               ?? Environment.GetEnvironmentVariable("MailSettings__SenderEmail");
        if (!string.IsNullOrWhiteSpace(env) && !IsPlaceholderCredentials(env, "valid-temp"))
            return env.Trim();

        return string.Empty;
    }

    private string GetEffectivePassword()
    {
        if (!string.IsNullOrWhiteSpace(_mailSettings.Password) && !IsPlaceholderCredentials("valid-temp", _mailSettings.Password))
            return _mailSettings.Password.Replace(" ", "").Trim();

        var env = Environment.GetEnvironmentVariable("MAIL_PASSWORD")
               ?? Environment.GetEnvironmentVariable("MailSettings__Password");
        if (!string.IsNullOrWhiteSpace(env) && !IsPlaceholderCredentials("valid-temp", env))
            return env.Replace(" ", "").Trim();

        return string.Empty;
    }

    private static bool IsPlaceholderCredentials(string senderEmail, string password)
    {
        return string.IsNullOrWhiteSpace(senderEmail) ||
               string.IsNullOrWhiteSpace(password) ||
               senderEmail.Contains("example.com", StringComparison.OrdinalIgnoreCase) ||
               senderEmail.Contains("your-", StringComparison.OrdinalIgnoreCase) ||
               password.Contains("your-", StringComparison.OrdinalIgnoreCase) ||
               password.Contains("placeholder", StringComparison.OrdinalIgnoreCase);
    }
}
