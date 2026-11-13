using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Payment.Domain.Entities;
using SmartParking.Payment.Infrastructure.Common;
using SmartParking.Payment.Infrastructure.Configuration;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Service for emailing VAT Invoices and receipts to customers using MailKit SMTP.
/// Supports a safe Dev Mode banner log when real SMTP credentials are not configured.
/// </summary>
public class VatInvoiceEmailService : IVatInvoiceEmailService
{
    private readonly MailSettings _mailSettings;
    private readonly ILogger<VatInvoiceEmailService> _logger;

    public VatInvoiceEmailService(IOptions<MailSettings> mailSettings, ILogger<VatInvoiceEmailService> logger)
    {
        _mailSettings = mailSettings.Value;
        _logger = logger;
    }

    public async Task SendVatInvoiceEmailAsync(VatInvoice invoice, string htmlContent, CancellationToken cancellationToken = default)
    {
        var subject = $"[Hóa đơn GTGT #{invoice.InvoiceNumber}] Hóa đơn điện tử dịch vụ Smart Parking - Ký hiệu {invoice.InvoiceSerial}";
        var senderEmail = GetEffectiveSenderEmail();
        var senderPassword = GetEffectivePassword();
        var senderName = !string.IsNullOrWhiteSpace(_mailSettings.SenderName) ? _mailSettings.SenderName : "Smart Parking System";

        if (IsPlaceholderCredentials(senderEmail, senderPassword))
        {
            _logger.LogWarning(
                "\n========================================================================================\n" +
                "[SMTP NOTICE - DEV MODE] Email credentials chưa được cấu hình đầy đủ trong MailSettings!\n" +
                "  Hành động: Gửi Hóa đơn GTGT điện tử (Electronic VAT Invoice)\n" +
                "  Người nhận: {BuyerEmail} ({BuyerName})\n" +
                "  Số hóa đơn: {InvoiceNumber} | Ký hiệu: {InvoiceSerial}\n" +
                "  Mã số thuế bên mua: {BuyerTaxCode}\n" +
                "  Tổng tiền thanh toán: {TotalAmount:N0} VND\n" +
                "========================================================================================",
                invoice.BuyerEmail, invoice.BuyerCompanyName, invoice.InvoiceNumber, invoice.InvoiceSerial, invoice.BuyerTaxCode, invoice.TotalAmount);
            return;
        }

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, senderEmail));
            message.To.Add(new MailboxAddress(invoice.BuyerCompanyName, invoice.BuyerEmail));
            message.Subject = subject;

            var bodyBuilder = new BodyBuilder
            {
                TextBody = $"Kính gửi Quý khách {invoice.BuyerCompanyName},\n\nSmart Parking xin gửi tới Quý khách Hóa đơn GTGT điện tử số {invoice.InvoiceNumber}, ký hiệu {invoice.InvoiceSerial} với tổng số tiền {invoice.TotalAmount:N0} đ.\n\nTrân trọng cảm ơn!",
                HtmlBody = htmlContent
            };

            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            client.Timeout = 15000;
            client.CheckCertificateRevocation = false;
            client.ServerCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) => sslPolicyErrors == System.Net.Security.SslPolicyErrors.None;

            var secureOption = _mailSettings.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto;
            await client.ConnectReliablyAsync(_mailSettings.SmtpServer, _mailSettings.Port, secureOption, cancellationToken);
            await client.AuthenticateAsync(senderEmail, senderPassword, cancellationToken);
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("Đã gửi email Hóa đơn GTGT #{InvoiceNumber} thành công tới {Email}", invoice.InvoiceNumber, invoice.BuyerEmail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gửi email Hóa đơn GTGT #{InvoiceNumber} tới {Email}", invoice.InvoiceNumber, invoice.BuyerEmail);
        }
    }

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
                "  Số tiền: {Amount:N0} VND\n" +
                "========================================================================================",
                toEmail, receipt.ReceiptNumber, receipt.Amount);
            return;
        }

        try
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(senderName, senderEmail));
            message.To.Add(new MailboxAddress(toEmail, toEmail));
            message.Subject = subject;

            var bodyBuilder = new BodyBuilder
            {
                TextBody = $"Smart Parking xin gửi biên nhận thanh toán số {receipt.ReceiptNumber} trị giá {receipt.Amount:N0} đ.",
                HtmlBody = htmlContent
            };

            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            client.Timeout = 15000;
            client.CheckCertificateRevocation = false;
            client.ServerCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) => sslPolicyErrors == System.Net.Security.SslPolicyErrors.None;

            var secureOption = _mailSettings.EnableSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto;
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
