using SmartParking.Notification.Application.Common.Interfaces;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Application.Features.Maintenance;

/// <summary>
/// Housekeeping run by background workers: re-queue stranded emails and enforce the retention limit.
/// </summary>
public class NotificationMaintenance
{
    /// <summary>Retention when Notification:RetentionDays is missing or not positive.</summary>
    public const int DefaultRetentionDays = 90;

    /// <summary>Upper bound for the configured retention; a huge value would make AddDays overflow and stop cleanup.</summary>
    public const int MaxRetentionDays = 3650;

    /// <summary>Most emails re-queued at startup; stays under the queue capacity so new Sends still fit.</summary>
    public const int MaxRequeuedOnStartup = 500;

    private readonly INotificationRepository _repository;
    private readonly INotificationEmailQueue _emailQueue;
    private readonly INotificationPushQueue? _pushQueue;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Creates the maintenance.
    /// </summary>
    /// <param name="repository">Notification store.</param>
    /// <param name="emailQueue">Background email queue.</param>
    /// <param name="clock">Clock.</param>
    /// <param name="pushQueue">Optional background push queue.</param>
    public NotificationMaintenance(
        INotificationRepository repository,
        INotificationEmailQueue emailQueue,
        TimeProvider clock,
        INotificationPushQueue? pushQueue = null)
    {
        _repository = repository;
        _emailQueue = emailQueue;
        _clock = clock;
        _pushQueue = pushQueue;
    }

    /// <summary>
    /// Queues again the emails still Pending (lost from the in-memory queue by a restart), oldest first.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many were queued.</returns>
    public async Task<int> RequeuePendingEmailsAsync(CancellationToken cancellationToken)
    {
        var ids = await _repository.GetPendingEmailIdsAsync(MaxRequeuedOnStartup, cancellationToken);
        return ids.Count(_emailQueue.TryEnqueue);
    }

    /// <summary>
    /// Queues again the external push notifications still Pending (lost from the in-memory queue by a restart), oldest first.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many were queued.</returns>
    public async Task<int> RequeuePendingPushesAsync(CancellationToken cancellationToken)
    {
        if (_pushQueue is null)
        {
            return 0;
        }

        var ids = await _repository.GetPendingPushIdsAsync(MaxRequeuedOnStartup, cancellationToken);
        return ids.Count(_pushQueue.TryEnqueue);
    }

    /// <summary>
    /// The oldest creation time that is still kept.
    /// </summary>
    /// <param name="retentionDays">Configured days; not positive means the default, above <see cref="MaxRetentionDays"/> is capped.</param>
    /// <returns>Cutoff (UTC); anything created before it is deleted.</returns>
    public DateTime RetentionCutoff(int retentionDays) =>
        _clock.GetUtcNow().UtcDateTime.AddDays(-(retentionDays > 0 ? Math.Min(retentionDays, MaxRetentionDays) : DefaultRetentionDays));

    /// <summary>
    /// Deletes notifications older than the retention period.
    /// </summary>
    /// <param name="retentionDays">Configured days; not positive means the default.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Rows deleted.</returns>
    public Task<int> DeleteExpiredAsync(int retentionDays, CancellationToken cancellationToken) =>
        _repository.DeleteCreatedBeforeAsync(RetentionCutoff(retentionDays), cancellationToken);
}
