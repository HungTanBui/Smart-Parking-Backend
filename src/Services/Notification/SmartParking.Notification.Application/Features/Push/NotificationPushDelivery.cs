using Microsoft.Extensions.Logging;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Push;

/// <summary>
/// Result of attempting to send an external push notification to one registered device.
/// </summary>
public enum PushDeliveryOutcome
{
    /// <summary>Push service accepted the notification payload.</summary>
    Sent,

    /// <summary>Delivery was skipped because the sender is unconfigured or unsupported.</summary>
    Skipped,

    /// <summary>The push endpoint/token is permanently invalid (e.g. HTTP 404/410) and must be deactivated.</summary>
    InvalidSubscription,

    /// <summary>Delivery failed due to a transient network or upstream error.</summary>
    TransientFailure
}

/// <summary>
/// Platform-agnostic push message payload built from a stored notification.
/// </summary>
/// <param name="NotificationId">Notification identifier.</param>
/// <param name="Title">Notification title.</param>
/// <param name="Body">Notification body.</param>
/// <param name="LinkUrl">Optional relative in-app URL.</param>
/// <param name="Category">Notification category name.</param>
/// <param name="Priority">Notification priority.</param>
public record PushMessage(
    Guid NotificationId,
    string Title,
    string Body,
    string? LinkUrl,
    string Category,
    NotificationPriority Priority);

/// <summary>
/// Extensible transport abstraction for delivering push notifications to a specific platform.
/// </summary>
public interface IPushSender
{
    /// <summary>Platform handled by this sender.</summary>
    PushPlatform Platform { get; }

    /// <summary>Whether this sender has the configuration required to deliver messages.</summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Sends the push message to a single registered device.
    /// </summary>
    /// <param name="device">Target device registration.</param>
    /// <param name="message">Notification payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The delivery outcome.</returns>
    Task<PushDeliveryOutcome> SendAsync(UserPushDevice device, PushMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// Delivers one stored notification to all active push devices of its recipient and records the outcome. Never throws.
/// </summary>
public class NotificationPushDelivery
{
    private readonly INotificationRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IReadOnlyList<IPushSender> _senders;
    private readonly TimeProvider _clock;
    private readonly ILogger<NotificationPushDelivery> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="NotificationPushDelivery"/>.
    /// </summary>
    /// <param name="repository">Notification repository.</param>
    /// <param name="unitOfWork">Unit of work.</param>
    /// <param name="senders">Registered platform push senders.</param>
    /// <param name="clock">System clock.</param>
    /// <param name="logger">Logger.</param>
    public NotificationPushDelivery(
        INotificationRepository repository,
        IUnitOfWork unitOfWork,
        IEnumerable<IPushSender> senders,
        TimeProvider clock,
        ILogger<NotificationPushDelivery> logger)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _senders = senders.ToList();
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Sends the external push notification to active devices and stores Sent, Skipped, Disabled, or Failed.
    /// </summary>
    /// <param name="notificationId">Notification identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The final push status (unchanged when not Pending), or null if the notification does not exist.</returns>
    public async Task<PushDeliveryStatus?> DeliverAsync(Guid notificationId, CancellationToken cancellationToken)
    {
        var notification = await _repository.GetByIdAsync(notificationId, cancellationToken);
        if (notification is null)
        {
            return null;
        }

        if (notification.PushStatus != PushDeliveryStatus.Pending)
        {
            return notification.PushStatus;
        }

        var preference = await _repository.GetPreferenceAsync(notification.UserId, cancellationToken);
        if (preference is { PushEnabled: false } && notification.Priority != NotificationPriority.High)
        {
            notification.SetPushStatus(PushDeliveryStatus.Disabled);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return PushDeliveryStatus.Disabled;
        }

        var devices = await _repository.GetActivePushDevicesAsync(notification.UserId, cancellationToken);
        if (devices.Count == 0)
        {
            notification.SetPushStatus(PushDeliveryStatus.Skipped);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return PushDeliveryStatus.Skipped;
        }

        var message = new PushMessage(
            notification.Id,
            notification.Title,
            notification.Body,
            notification.LinkUrl,
            notification.Category.ToString(),
            notification.Priority);

        var now = _clock.GetUtcNow().UtcDateTime;
        var sentCount = 0;
        var attemptedCount = 0;

        foreach (var device in devices)
        {
            var sender = _senders.FirstOrDefault(s => s.Platform == device.Platform && s.IsConfigured);
            if (sender is null)
            {
                continue;
            }

            attemptedCount++;
            var outcome = await SendToDeviceSafeAsync(sender, device, message, cancellationToken);
            if (outcome == PushDeliveryOutcome.Sent)
            {
                sentCount++;
            }
            else if (outcome == PushDeliveryOutcome.InvalidSubscription)
            {
                device.Deactivate(now);
                _logger.LogInformation(
                    "Deactivated invalid push device {DeviceId} for notification {NotificationId}",
                    device.Id,
                    notificationId);
            }
        }

        var finalStatus = sentCount > 0
            ? PushDeliveryStatus.Sent
            : attemptedCount == 0
                ? PushDeliveryStatus.Skipped
                : PushDeliveryStatus.Failed;

        notification.SetPushStatus(finalStatus);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return finalStatus;
    }

    private async Task<PushDeliveryOutcome> SendToDeviceSafeAsync(
        IPushSender sender,
        UserPushDevice device,
        PushMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            return await sender.SendAsync(device, message, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Push delivery threw {ErrorType} for notification {NotificationId} and device {DeviceId}",
                ex.GetType().Name,
                message.NotificationId,
                device.Id);
            return PushDeliveryOutcome.TransientFailure;
        }
    }
}
