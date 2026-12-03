using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Email;

/// <summary>
/// Who an email goes to, from Identity.
/// </summary>
public record EmailRecipient(string Email, string FullName, bool IsActive);

/// <summary>
/// Looks up a user's address in Identity.
/// </summary>
public interface IRecipientDirectory
{
    /// <summary>
    /// Gets the recipient, or null when the user does not exist.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The recipient or null.</returns>
    Task<EmailRecipient?> GetAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// A ready-to-send email.
/// </summary>
public record EmailMessage(string ToEmail, string ToName, string Subject, string TextBody, string HtmlBody);

/// <summary>
/// Sends email over SMTP.
/// </summary>
public interface IEmailSender
{
    /// <summary>Whether SMTP credentials are configured.</summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Sends the message; throws on failure.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Builds the notification email. Every variable is HTML-encoded because titles and bodies come from other services.
/// </summary>
public static partial class NotificationEmailTemplate
{
    /// <summary>Where the app runs, for the "open in app" button.</summary>
    public const string DefaultAppBaseUrl = "http://localhost:5173";

    /// <summary>
    /// Builds subject, text and HTML for a notification.
    /// </summary>
    /// <param name="notification">The notification.</param>
    /// <param name="recipient">The recipient.</param>
    /// <param name="appBaseUrl">Frontend base URL without trailing slash.</param>
    /// <returns>The email.</returns>
    public static EmailMessage Build(UserNotification notification, EmailRecipient recipient, string appBaseUrl)
    {
        var name = WebUtility.HtmlEncode(recipient.FullName);
        var title = Highlight(WebUtility.HtmlEncode(notification.Title));
        var body = Highlight(WebUtility.HtmlEncode(notification.Body));
        var link = notification.LinkUrl == null ? null : appBaseUrl.TrimEnd('/') + notification.LinkUrl;
        var button = link == null
            ? string.Empty
            : $"""
                <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="margin:20px 0 10px;">
                  <tr>
                    <td style="border-radius:8px;background:#059669;">
                      <a href="{WebUtility.HtmlEncode(link)}" style="display:inline-block;padding:12px 26px;font-size:14px;font-weight:700;color:#ffffff;text-decoration:none;border-radius:8px;letter-spacing:0.2px;">Mở trong ứng dụng</a>
                    </td>
                  </tr>
                </table>
              """;

        var html = $"""
            <!DOCTYPE html>
            <html lang="vi">
            <head>
              <meta charset="UTF-8">
              <meta name="viewport" content="width=device-width, initial-scale=1.0">
            </head>
            <body style="margin:0;padding:24px 12px;background-color:#f1f5f9;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;color:#1e293b;">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="max-width:560px;margin:0 auto;background:#ffffff;border-radius:16px;border:1px solid #e2e8f0;overflow:hidden;box-shadow:0 4px 20px rgba(0,0,0,0.05);">
                <tr>
                  <td style="background:linear-gradient(135deg, #059669 0%, #1e3a8a 100%);padding:24px 28px;text-align:left;">
                    <div style="font-size:11px;font-weight:700;color:#a7f3d0;text-transform:uppercase;letter-spacing:1px;margin-bottom:4px;">SPACEIN SMART PARKING</div>
                    <div style="font-size:20px;font-weight:800;color:#ffffff;letter-spacing:-0.3px;">Hệ Thống Đỗ Xe Thông Minh</div>
                  </td>
                </tr>
                <tr>
                  <td style="padding:28px 28px 20px;">
                    <p style="font-size:15px;color:#334155;margin:0 0 16px;">Xin chào <strong style="color:#0f172a;">{name}</strong>,</p>
                    <h2 style="font-size:18px;font-weight:800;color:#0f172a;margin:0 0 12px;line-height:1.4;">{title}</h2>
                    <div style="font-size:14px;color:#475569;line-height:1.6;white-space:pre-line;background:#f8fafc;padding:16px;border-radius:10px;border-left:3px solid #059669;margin-bottom:20px;">{body}</div>
                    {button}
                  </td>
                </tr>
                <tr>
                  <td style="padding:16px 28px 24px;border-top:1px solid #f1f5f9;background:#fafafa;text-align:center;">
                    <p style="margin:0 0 6px;font-size:12px;color:#64748b;">Hotline hỗ trợ 24/7: <strong style="color:#0f172a;">1900 8888</strong> | Email: <a href="mailto:support@smartparking.vn" style="color:#059669;text-decoration:none;">support@smartparking.vn</a></p>
                    <p style="margin:0;font-size:11px;color:#94a3b8;">Bạn có thể tắt email thông báo trong Hồ sơ &gt; Thông báo.</p>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;
        var text = $"Xin chào {recipient.FullName},\n\n{StripMarkers(notification.Title)}\n{StripMarkers(notification.Body)}\n" +
                   (link == null ? string.Empty : $"\n{link}\n") +
                   "\nBạn có thể tắt email thông báo trong Hồ sơ > Thông báo.";

        // Subject is a header, not HTML; strip line breaks so it cannot add headers.
        var subject = $"[Smart Parking] {StripMarkers(notification.Title).ReplaceLineEndings(" ")}";
        return new EmailMessage(recipient.Email, recipient.FullName, subject, text, html);
    }

    /// <summary>
    /// Turns **fact** markers into bold. Call it only on already HTML-encoded text, so a marker can add nothing but &lt;strong&gt;.
    /// </summary>
    /// <param name="encoded">HTML-encoded text.</param>
    /// <returns>The text with markers as &lt;strong&gt;.</returns>
    public static string Highlight(string encoded) => MarkerRegex().Replace(encoded, "<strong>$1</strong>");

    /// <summary>
    /// Removes the ** markers for plain-text places (subject, text body).
    /// </summary>
    /// <param name="value">Text with markers.</param>
    /// <returns>The text without markers.</returns>
    public static string StripMarkers(string value) => value.Replace("**", string.Empty);

    [GeneratedRegex(@"\*\*(.+?)\*\*", RegexOptions.Singleline)]
    private static partial Regex MarkerRegex();
}

/// <summary>
/// Sends the email of one stored notification and records the outcome. Never throws.
/// </summary>
public class NotificationEmailDelivery
{
    private readonly INotificationRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IRecipientDirectory _directory;
    private readonly IEmailSender _sender;
    private readonly ILogger<NotificationEmailDelivery> _logger;

    /// <summary>
    /// Creates the delivery.
    /// </summary>
    /// <param name="repository">Notification store.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="directory">Identity lookup.</param>
    /// <param name="sender">SMTP sender.</param>
    /// <param name="logger">Logger.</param>
    public NotificationEmailDelivery(
        INotificationRepository repository,
        IUnitOfWork unitOfWork,
        IRecipientDirectory directory,
        IEmailSender sender,
        ILogger<NotificationEmailDelivery> logger)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _directory = directory;
        _sender = sender;
        _logger = logger;
    }

    /// <summary>
    /// Sends the email and stores Sent, Skipped or Failed. Logs ids only, never addresses or content.
    /// </summary>
    /// <param name="notificationId">Notification id.</param>
    /// <param name="appBaseUrl">Frontend base URL for links.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The final email status (unchanged when it was not Pending), or null when the notification is gone.</returns>
    public async Task<EmailDeliveryStatus?> DeliverAsync(Guid notificationId, string appBaseUrl, CancellationToken cancellationToken)
    {
        var notification = await _repository.GetByIdAsync(notificationId, cancellationToken);
        if (notification == null)
        {
            return null;
        }

        // The startup re-queue can queue an id that Send also queued; only the first pass sends.
        if (notification.EmailStatus != EmailDeliveryStatus.Pending)
        {
            return notification.EmailStatus;
        }

        EmailDeliveryStatus status;
        try
        {
            var recipient = _sender.IsConfigured ? await _directory.GetAsync(notification.UserId, cancellationToken) : null;
            if (recipient is not { IsActive: true } || string.IsNullOrWhiteSpace(recipient.Email))
            {
                status = EmailDeliveryStatus.Skipped;
                _logger.LogInformation("Email skipped for notification {NotificationId} (SMTP not configured or no active address)", notificationId);
            }
            else
            {
                await _sender.SendAsync(NotificationEmailTemplate.Build(notification, recipient, appBaseUrl), cancellationToken);
                status = EmailDeliveryStatus.Sent;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // shortcut: no retry queue yet; a failed email stays Failed, upgrade when users report missing mails.
            _logger.LogWarning("Email failed for notification {NotificationId}: {ErrorType}", notificationId, ex.GetType().Name);
            status = EmailDeliveryStatus.Failed;
        }

        // shortcut: at-least-once; if SaveChanges fails after SMTP accepted the mail, the row stays Pending and a requeue sends it again.
        // Upgrade to an outbox or an SMTP idempotency key (Message-ID) if duplicate mails are reported.
        notification.SetEmailStatus(status);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return status;
    }
}
