using MailKit.Net.Smtp;
using MailKit.Security;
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

    public EmailService(IOptions<MailSettings> mailSettings, ILogger<EmailService> logger)
    {
        _mailSettings = mailSettings.Value;
        _logger = logger;
    }

    public async Task SendVerificationEmailAsync(string toEmail, string fullName, string verificationCode, CancellationToken cancellationToken = default)
    {
        // 1. Check if developer has not yet configured actual Gmail credentials in appsettings.json
        if (IsPlaceholderCredentials(_mailSettings.SenderEmail, _mailSettings.Password))
        {
            _logger.LogWarning(
                "========================================================================================\n" +
                "[SMTP NOTICE - DEV MODE] Email credentials in appsettings.json are still placeholders!\n" +
                "  SenderEmail: {Sender}\n" +
                "  Target: {Email} ({FullName})\n" +
                "  >>> VERIFICATION OTP CODE IS: [{Code}] <<<\n" +
                "To send real emails to your Gmail inbox:\n" +
                "  1. Go to Google Account -> Security -> 2-Step Verification -> App Passwords.\n" +
                "  2. Create a 16-character App Password (e.g. 'abcd efgh ijkl mnop').\n" +
                "  3. Put your Gmail & 16-character password into 'MailSettings' in appsettings.json.\n" +
                "========================================================================================",
                _mailSettings.SenderEmail, toEmail, fullName, verificationCode);
            return;
        }

        // 2. Build and dispatch transactional email optimized for inbox deliverability
        try
        {
            var message = new MimeMessage();

            // Set standard anti-spam headers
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

            // Clean, non-spammy subject line with OTP code and brand name
            message.Subject = $"{verificationCode} is your Smart Parking verification code";
            message.Priority = MessagePriority.Normal;
            message.Headers.Add("X-Mailer", "SmartParking Security System");
            message.Headers.Add("X-Auto-Response-Suppress", "All");

            // Multi-part alternative: Provide both plain text and HTML to satisfy spam filters
            var bodyBuilder = new BodyBuilder
            {
                TextBody = BuildVerificationPlainTextBody(fullName, verificationCode),
                HtmlBody = BuildVerificationHtmlBody(fullName, verificationCode)
            };
            message.Body = bodyBuilder.ToMessageBody();

            using var smtp = new SmtpClient();
            smtp.Timeout = 15000; // 15 seconds

            // Auto-detect SSL mode: Port 465 uses SSL On Connect, Port 587 uses StartTLS
            var socketOptions = _mailSettings.Port == 465
                ? SecureSocketOptions.SslOnConnect
                : SecureSocketOptions.StartTls;

            await smtp.ConnectAsync(_mailSettings.SmtpServer, _mailSettings.Port, socketOptions, cancellationToken);
            await smtp.AuthenticateAsync(_mailSettings.SenderEmail, _mailSettings.Password, cancellationToken);
            await smtp.SendAsync(message, cancellationToken);
            await smtp.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("Verification email successfully sent to {Email}. Code: {Code}", toEmail, verificationCode);
        }
        catch (AuthenticationException authEx)
        {
            _logger.LogError(
                authEx,
                "[GMAIL SMTP AUTHENTICATION FAILED] Could not log in with {SenderEmail}. Reason: {Msg}.\n" +
                "IMPORTANT: Google SMTP requires a 16-character 'App Password' (Mật khẩu ứng dụng) - not your personal login password!\n" +
                "DEV FALLBACK OTP for {Email}: [{Code}]",
                _mailSettings.SenderEmail, authEx.Message, toEmail, verificationCode);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "[SMTP SEND ERROR] Failed to send email to {Email}. Reason: {Msg}.\nDEV FALLBACK OTP: [{Code}]",
                toEmail, ex.Message, verificationCode);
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

    private static string BuildVerificationHtmlBody(string fullName, string code)
    {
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
}
