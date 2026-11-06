using System.Net;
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
public static class NotificationEmailTemplate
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
        var title = WebUtility.HtmlEncode(notification.Title);
        var body = WebUtility.HtmlEncode(notification.Body);
        var link = notification.LinkUrl == null ? null : appBaseUrl.TrimEnd('/') + notification.LinkUrl;
        var button = link == null
            ? string.Empty
            : $"""<p><a href="{WebUtility.HtmlEncode(link)}" style="background:#1e3a8a;color:#fff;padding:10px 18px;border-radius:6px;text-decoration:none">Mở trong ứng dụng</a></p>""";

        var html = $"""
            <!DOCTYPE html>
            <html lang="vi"><body style="font-family:Arial,sans-serif;color:#0f172a">
            <p>Xin chào <strong>{name}</strong>,</p>
            <h2 style="font-size:18px">{title}</h2>
            <p style="white-space:pre-line">{body}</p>
            {button}
            <p style="color:#64748b;font-size:12px">Bạn có thể tắt email thông báo trong Hồ sơ &gt; Thông báo.</p>
            </body></html>
            """;
        var text = $"Xin chào {recipient.FullName},\n\n{notification.Title}\n{notification.Body}\n" +
                   (link == null ? string.Empty : $"\n{link}\n") +
                   "\nBạn có thể tắt email thông báo trong Hồ sơ > Thông báo.";

        // Subject is a header, not HTML; strip line breaks so it cannot add headers.
        var subject = $"[Smart Parking] {notification.Title.ReplaceLineEndings(" ")}";
        return new EmailMessage(recipient.Email, recipient.FullName, subject, text, html);
    }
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
    /// <returns>The final email status, or null when the notification is gone.</returns>
    public async Task<EmailDeliveryStatus?> DeliverAsync(Guid notificationId, string appBaseUrl, CancellationToken cancellationToken)
    {
        var notification = await _repository.GetByIdAsync(notificationId, cancellationToken);
        if (notification == null)
        {
            return null;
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

        notification.SetEmailStatus(status);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return status;
    }
}
