using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using SmartParking.Notification.Application.Features.Email;

namespace SmartParking.Notification.Infrastructure.Mail;

/// <summary>
/// SMTP settings; same section and .env keys (MAIL_*) as Identity.
/// </summary>
public class MailSettings
{
    public const string SectionName = "MailSettings";

    public string SmtpServer { get; set; } = "smtp.gmail.com";
    public int Port { get; set; } = 587;
    public string SenderName { get; set; } = "Smart Parking System";
    public string SenderEmail { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

/// <summary>
/// Sends email with MailKit.
/// </summary>
public class SmtpEmailSender : IEmailSender
{
    private readonly MailSettings _settings;

    /// <summary>
    /// Creates the sender.
    /// </summary>
    /// <param name="settings">SMTP settings.</param>
    public SmtpEmailSender(IOptions<MailSettings> settings) => _settings = settings.Value;

    /// <summary>
    /// True when the sender address and password are set and are not the .env.example placeholders.
    /// </summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_settings.SenderEmail) &&
        !string.IsNullOrWhiteSpace(_settings.Password) &&
        !_settings.SenderEmail.Contains("your-gmail", StringComparison.OrdinalIgnoreCase) &&
        !_settings.Password.Contains("your-gmail", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Sends one message.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(_settings.SenderName, _settings.SenderEmail.Trim()));
        mime.To.Add(new MailboxAddress(message.ToName, message.ToEmail));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { TextBody = message.TextBody, HtmlBody = message.HtmlBody }.ToMessageBody();

        using var smtp = new SmtpClient { Timeout = 15000 };
        smtp.CheckCertificateRevocation = false;
        smtp.ServerCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) => sslPolicyErrors == System.Net.Security.SslPolicyErrors.None;
        var socketOptions = _settings.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
        await smtp.ConnectReliablyAsync(_settings.SmtpServer, _settings.Port, socketOptions, cancellationToken);
        // Gmail app passwords are shown with spaces; Identity strips them the same way.
        await smtp.AuthenticateAsync(_settings.SenderEmail.Trim(), _settings.Password.Replace(" ", "").Trim(), cancellationToken);
        await smtp.SendAsync(mime, cancellationToken);
        await smtp.DisconnectAsync(true, cancellationToken);
    }
}
