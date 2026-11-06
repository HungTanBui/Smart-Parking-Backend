using System.Net;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Utils;
using SmartParking.Identity.Application.Interfaces.Mail;

namespace SmartParking.Identity.Infrastructure.Mail;

public class EmailService : IEmailService
{
    private readonly MailSettings _mailSettings;
    private readonly ILogger<EmailService> _logger;
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// Creates the SMTP email sender.
    /// </summary>
    /// <param name="mailSettings">SMTP settings.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="environment">Host environment; OTP fallback logging is allowed only in Development.</param>
    public EmailService(IOptions<MailSettings> mailSettings, ILogger<EmailService> logger, IHostEnvironment environment)
    {
        _mailSettings = mailSettings.Value;
        _logger = logger;
        _environment = environment;
    }

    public async Task SendVerificationEmailAsync(string toEmail, string fullName, string verificationCode, CancellationToken cancellationToken = default)
    {
        var subject = $"{verificationCode} is your Smart Parking verification code";
        var textBody = BuildVerificationPlainTextBody(fullName, verificationCode);
        var htmlBody = BuildVerificationHtmlBody(fullName, verificationCode);

        await SendEmailCoreAsync(toEmail, fullName, subject, textBody, htmlBody, "Verification", verificationCode, cancellationToken);
    }

    public async Task SendPasswordResetEmailAsync(string toEmail, string fullName, string resetCode, CancellationToken cancellationToken = default)
    {
        var subject = $"{resetCode} là mã xác thực đặt lại mật khẩu Smart Parking";
        var textBody = BuildPasswordResetPlainTextBody(fullName, resetCode);
        var htmlBody = BuildPasswordResetHtmlBody(fullName, resetCode);

        await SendEmailCoreAsync(toEmail, fullName, subject, textBody, htmlBody, "Password Reset", resetCode, cancellationToken);
    }

    /// <summary>
    /// Sends one transactional email over SMTP; failures are logged and swallowed.
    /// </summary>
    /// <param name="toEmail">Recipient address.</param>
    /// <param name="fullName">Recipient display name.</param>
    /// <param name="subject">Mail subject.</param>
    /// <param name="textBody">Plain-text body.</param>
    /// <param name="htmlBody">HTML body.</param>
    /// <param name="actionName">Action label used in logs.</param>
    /// <param name="code">The one-time code, logged only in Development fallbacks.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task SendEmailCoreAsync(
        string toEmail,
        string fullName,
        string subject,
        string textBody,
        string htmlBody,
        string actionName,
        string code,
        CancellationToken cancellationToken)
    {
        // A live OTP in a shared log is as good as the code itself, so only Development logs it.
        var fallbackCode = _environment.IsDevelopment() ? code : "(hidden outside Development)";

        // 1. Check if developer has not yet configured actual Gmail credentials in appsettings.json
        if (IsPlaceholderCredentials(_mailSettings.SenderEmail, _mailSettings.Password))
        {
            _logger.LogWarning(
                "========================================================================================\n" +
                "[SMTP NOTICE - DEV MODE] Email credentials in appsettings.json are still placeholders!\n" +
                "  SenderEmail: {Sender}\n" +
                "  Action: {Action}\n" +
                "  Target: {Email} ({FullName})\n" +
                "  >>> {ActionName} OTP CODE IS: [{Code}] <<<\n" +
                "========================================================================================",
                _mailSettings.SenderEmail, actionName, toEmail, fullName, actionName, fallbackCode);
            return;
        }

        // 2. Build and dispatch transactional email optimized for inbox deliverability
        try
        {
            var message = new MimeMessage();
            message.Date = DateTimeOffset.UtcNow;

            var domain = "gmail.com";
            if (!string.IsNullOrWhiteSpace(_mailSettings.SenderEmail) && _mailSettings.SenderEmail.Contains('@'))
            {
                var parts = _mailSettings.SenderEmail.Split('@');
                if (parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]))
                {
                    domain = parts[1];
                }
            }
            message.MessageId = MimeUtils.GenerateMessageId(domain);

            var senderDisplayName = string.IsNullOrWhiteSpace(_mailSettings.SenderName) ? "Smart Parking System" : _mailSettings.SenderName;
            message.From.Add(new MailboxAddress(senderDisplayName, _mailSettings.SenderEmail));
            message.ReplyTo.Add(new MailboxAddress(senderDisplayName, _mailSettings.SenderEmail));
            message.To.Add(new MailboxAddress(fullName, toEmail));

            message.Subject = subject;
            message.Priority = MessagePriority.Normal;
            message.Headers.Add("X-Mailer", "SmartParking Security System");
            message.Headers.Add("X-Auto-Response-Suppress", "All");

            var bodyBuilder = new BodyBuilder
            {
                TextBody = textBody,
                HtmlBody = htmlBody
            };
            message.Body = bodyBuilder.ToMessageBody();

            using var smtp = new SmtpClient();
            smtp.Timeout = 15000;
            smtp.CheckCertificateRevocation = false;

            var socketOptions = _mailSettings.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;

            await smtp.ConnectAsync(_mailSettings.SmtpServer, _mailSettings.Port, socketOptions, cancellationToken);
            var cleanEmail = _mailSettings.SenderEmail?.Trim() ?? string.Empty;
            var cleanPassword = _mailSettings.Password?.Replace(" ", "").Trim() ?? string.Empty;
            await smtp.AuthenticateAsync(cleanEmail, cleanPassword, cancellationToken);
            await smtp.SendAsync(message, cancellationToken);
            await smtp.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("{Action} email successfully sent to {Email}.", actionName, toEmail);
        }
        catch (AuthenticationException authEx)
        {
            _logger.LogError(
                authEx,
                "[GMAIL SMTP AUTHENTICATION FAILED] Could not log in with {SenderEmail}. Reason: {Msg}.\n" +
                "DEV FALLBACK OTP for {Email}: [{Code}]",
                _mailSettings.SenderEmail, authEx.Message, toEmail, fallbackCode);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "[SMTP SEND ERROR] Failed to send {Action} email to {Email}. Reason: {Msg}.\nDEV FALLBACK OTP: [{Code}]",
                actionName, toEmail, ex.Message, fallbackCode);
        }
    }

    private static bool IsPlaceholderCredentials(string? email, string? password)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return true;

        if (email.Contains("your-gmail", StringComparison.OrdinalIgnoreCase) ||
            password.Contains("your-gmail", StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    private static string BuildVerificationPlainTextBody(string fullName, string code)
    {
        return $"""
        Smart Parking System - Email Verification

        Hello {fullName},

        Please use the 6-digit verification code below to verify your email address and activate your Smart Parking account:

        Verification Code: {code}
        (Valid for 15 minutes)

        Security Notice:
        Never share this verification code with anyone. Smart Parking administrators will never ask for your code.

        If you did not request this verification, you can safely ignore this email.

        ---
        © 2026 Smart Parking System. All rights reserved.
        Automated transactional message. Please do not reply directly.
        """;
    }

    /// <summary>
    /// Builds the HTML body of the verification mail.
    /// </summary>
    /// <param name="fullName">Recipient name (HTML-encoded here).</param>
    /// <param name="code">The one-time code.</param>
    /// <returns>The HTML body.</returns>
    private static string BuildVerificationHtmlBody(string fullName, string code)
    {
        // The name is user-typed; encode it so it cannot inject markup into the mail.
        fullName = WebUtility.HtmlEncode(fullName);
        return $$"""
        <!DOCTYPE html>
        <html lang="en">
        <head>
            <meta charset="UTF-8">
            <meta name="viewport" content="width=device-width, initial-scale=1.0">
            <title>Smart Parking - Email Verification</title>
        </head>
        <body style="margin: 0; padding: 0; background-color: #f8fafc; font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; color: #1e293b;">
            <!-- Hidden preheader text to prevent bad inbox preview snippets -->
            <div style="display: none; max-height: 0px; overflow: hidden; mso-hide: all; font-size: 1px; line-height: 1px; color: #ffffff;">
                Your Smart Parking verification code is {{code}}. This code is valid for 15 minutes.
            </div>

            <table role="presentation" border="0" cellpadding="0" cellspacing="0" width="100%" style="background-color: #f8fafc; padding: 30px 15px;">
                <tr>
                    <td align="center">
                        <table role="presentation" border="0" cellpadding="0" cellspacing="0" width="100%" style="max-width: 540px; background-color: #ffffff; border-radius: 12px; overflow: hidden; border: 1px solid #e2e8f0; box-shadow: 0 4px 6px -1px rgba(0, 0, 0, 0.05);">
                            <!-- Header -->
                            <tr>
                                <td style="background-color: #1e3a8a; padding: 32px 30px; text-align: center;">
                                    <h1 style="margin: 0; color: #ffffff; font-size: 22px; font-weight: 700; letter-spacing: 0.5px;">Smart Parking System</h1>
                                    <p style="margin: 6px 0 0 0; color: #93c5fd; font-size: 13px;">Secure Identity &amp; Access Management</p>
                                </td>
                            </tr>
                            
                            <!-- Content -->
                            <tr>
                                <td style="padding: 36px 32px 28px 32px;">
                                    <h2 style="margin: 0 0 16px 0; color: #0f172a; font-size: 18px; font-weight: 600;">Confirm your email address</h2>
                                    <p style="margin: 0 0 16px 0; font-size: 15px; line-height: 24px; color: #475569;">
                                        Hello <strong>{{fullName}}</strong>,
                                    </p>
                                    <p style="margin: 0 0 24px 0; font-size: 15px; line-height: 24px; color: #475569;">
                                        Please use the 6-digit verification code below to verify your email address and activate your account:
                                    </p>
                                    
                                    <!-- OTP Box -->
                                    <table role="presentation" border="0" cellpadding="0" cellspacing="0" width="100%" style="margin-bottom: 24px;">
                                        <tr>
                                            <td align="center" style="background-color: #f1f5f9; border: 2px dashed #3b82f6; border-radius: 10px; padding: 22px;">
                                                <div style="font-size: 36px; font-weight: 800; letter-spacing: 8px; color: #1e3a8a; font-family: 'Courier New', Courier, monospace;">
                                                    {{code}}
                                                </div>
                                                <div style="margin-top: 8px; font-size: 12px; color: #64748b; font-weight: 500;">
                                                    Valid for 15 minutes
                                                </div>
                                            </td>
                                        </tr>
                                    </table>

                                    <p style="margin: 0 0 8px 0; font-size: 14px; line-height: 20px; color: #64748b;">
                                        <strong>Security notice:</strong> Do not share this code with anyone. Smart Parking administrators will never ask for your code.
                                    </p>
                                    <p style="margin: 0; font-size: 13px; line-height: 20px; color: #94a3b8;">
                                        If you did not request this verification, you can safely ignore this email.
                                    </p>
                                </td>
                            </tr>

                            <!-- Footer (Compliant with Anti-Spam / CAN-SPAM standards) -->
                            <tr>
                                <td style="background-color: #f8fafc; padding: 20px 30px; text-align: center; border-top: 1px solid #e2e8f0;">
                                    <p style="margin: 0 0 4px 0; font-size: 12px; color: #64748b;">
                                        &copy; 2026 Smart Parking System. All rights reserved.
                                    </p>
                                    <p style="margin: 0; font-size: 11px; color: #94a3b8;">
                                        Automated transactional security email. Please do not reply directly.
                                    </p>
                                </td>
                            </tr>
                        </table>
                    </td>
                </tr>
            </table>
        </body>
        </html>
        """;
    }

    private static string BuildPasswordResetPlainTextBody(string fullName, string code)
    {
        return $"""
        Smart Parking System - Đặt lại mật khẩu

        Xin chào {fullName},

        Hệ thống nhận được yêu cầu đặt lại mật khẩu cho tài khoản Smart Parking của bạn.
        Vui lòng sử dụng mã xác nhận OTP 6 số dưới đây:

        Mã OTP xác nhận: {code}
        (Mã có hiệu lực trong 15 phút)

        Lưu ý bảo mật:
        Tuyệt đối không cung cấp mã OTP này cho bất kỳ ai để đảm bảo an toàn cho tài khoản của bạn.
        Nếu bạn không yêu cầu đặt lại mật khẩu, vui lòng bỏ qua email này.

        ---
        © 2026 Smart Parking System. All rights reserved.
        """;
    }

    /// <summary>
    /// Builds the HTML body of the password reset mail.
    /// </summary>
    /// <param name="fullName">Recipient name (HTML-encoded here).</param>
    /// <param name="code">The one-time code.</param>
    /// <returns>The HTML body.</returns>
    private static string BuildPasswordResetHtmlBody(string fullName, string code)
    {
        // The name is user-typed; encode it so it cannot inject markup into the mail.
        fullName = WebUtility.HtmlEncode(fullName);
        return $$"""
        <!DOCTYPE html>
        <html lang="vi">
        <head>
            <meta charset="UTF-8">
            <meta name="viewport" content="width=device-width, initial-scale=1.0">
            <title>Smart Parking - Đặt lại mật khẩu</title>
        </head>
        <body style="margin: 0; padding: 0; background-color: #f8fafc; font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; color: #1e293b;">
            <div style="display: none; max-height: 0px; overflow: hidden; mso-hide: all; font-size: 1px; line-height: 1px; color: #ffffff;">
                Mã OTP đặt lại mật khẩu của bạn là {{code}}. Mã có hiệu lực trong 15 phút.
            </div>

            <table role="presentation" border="0" cellpadding="0" cellspacing="0" width="100%" style="background-color: #f8fafc; padding: 30px 15px;">
                <tr>
                    <td align="center">
                        <table role="presentation" border="0" cellpadding="0" cellspacing="0" width="100%" style="max-width: 540px; background-color: #ffffff; border-radius: 12px; overflow: hidden; border: 1px solid #e2e8f0; box-shadow: 0 4px 6px -1px rgba(0, 0, 0, 0.05);">
                            <!-- Header -->
                            <tr>
                                <td style="background-color: #0b3b2c; padding: 32px 30px; text-align: center;">
                                    <h1 style="margin: 0; color: #ffffff; font-size: 22px; font-weight: 700; letter-spacing: 0.5px;">SPACEIN SMART PARKING</h1>
                                    <p style="margin: 6px 0 0 0; color: #a7f3d0; font-size: 13px;">Yêu cầu đặt lại mật khẩu tài khoản</p>
                                </td>
                            </tr>
                            
                            <!-- Content -->
                            <tr>
                                <td style="padding: 36px 30px 30px 30px;">
                                    <h2 style="margin: 0 0 16px 0; font-size: 18px; font-weight: 600; color: #0f172a;">
                                        Xin chào {{fullName}},
                                    </h2>
                                    <p style="margin: 0 0 24px 0; font-size: 14px; line-height: 22px; color: #475569;">
                                        Chúng tôi nhận được yêu cầu đặt lại mật khẩu cho tài khoản của bạn. Vui lòng nhập mã OTP 6 chữ số dưới đây để tiếp tục tạo mật khẩu mới:
                                    </p>

                                    <!-- OTP Box -->
                                    <table role="presentation" border="0" cellpadding="0" cellspacing="0" width="100%" style="margin: 0 0 28px 0;">
                                        <tr>
                                            <td align="center" style="background-color: #f0fdf4; border: 2px dashed #10b981; border-radius: 10px; padding: 20px;">
                                                <div style="font-size: 36px; font-weight: 800; letter-spacing: 8px; color: #0b3b2c; font-family: 'Courier New', monospace;">
                                                    {{code}}
                                                </div>
                                                <div style="margin-top: 8px; font-size: 12px; color: #059669; font-weight: 600;">
                                                    Hiệu lực trong 15 phút
                                                </div>
                                            </td>
                                        </tr>
                                    </table>

                                    <p style="margin: 0 0 8px 0; font-size: 14px; line-height: 20px; color: #64748b;">
                                        <strong>Lưu ý bảo mật:</strong> Tuyệt đối không cung cấp mã xác thực này cho người khác.
                                    </p>
                                    <p style="margin: 0; font-size: 13px; line-height: 20px; color: #94a3b8;">
                                        Nếu bạn không yêu cầu đặt lại mật khẩu, bạn có thể an tâm bỏ qua email này.
                                    </p>
                                </td>
                            </tr>

                            <!-- Footer -->
                            <tr>
                                <td style="background-color: #f8fafc; padding: 20px 30px; text-align: center; border-top: 1px solid #e2e8f0;">
                                    <p style="margin: 0 0 4px 0; font-size: 12px; color: #64748b;">
                                        &copy; 2026 SPACEIN Smart Parking System. All rights reserved.
                                    </p>
                                </td>
                            </tr>
                        </table>
                    </td>
                </tr>
            </table>
        </body>
        </html>
        """;
    }
}
