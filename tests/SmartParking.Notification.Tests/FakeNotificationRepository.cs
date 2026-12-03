using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Domain.Interfaces;

namespace SmartParking.Notification.Tests;

/// <summary>
/// In-memory repository that enforces the (UserId, DedupKey) unique index like SQL Server does.
/// </summary>
public class FakeNotificationRepository : INotificationRepository, IUnitOfWork
{
    public List<UserNotification> Rows { get; } = [];
    public List<NotificationPreference> Preferences { get; } = [];
    public List<UserPushDevice> PushDevices { get; } = [];
    public int SaveCount { get; private set; }

    /// <inheritdoc />
    public virtual Task<bool> TryInsertAsync(UserNotification notification, CancellationToken cancellationToken = default)
    {
        if (Rows.Any(x => x.UserId == notification.UserId && x.DedupKey == notification.DedupKey))
        {
            return Task.FromResult(false);
        }

        Rows.Add(notification);
        SaveCount++;
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public virtual Task<UserNotification?> GetByDedupKeyAsync(Guid userId, string dedupKey, CancellationToken cancellationToken = default) =>
        Task.FromResult(Rows.FirstOrDefault(x => x.UserId == userId && x.DedupKey == dedupKey));

    /// <inheritdoc />
    public virtual Task<UserNotification?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Rows.FirstOrDefault(x => x.Id == id));

    /// <inheritdoc />
    public virtual Task<UserNotification?> GetForUserAsync(Guid id, Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Rows.FirstOrDefault(x => x.Id == id && x.UserId == userId));

    /// <inheritdoc />
    public virtual Task<(IReadOnlyList<UserNotification> Items, int TotalCount)> GetPageAsync(
        Guid userId, bool unreadOnly, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = Rows.Where(x => x.UserId == userId && (!unreadOnly || !x.IsRead)).OrderByDescending(x => x.CreatedAt).ToList();
        IReadOnlyList<UserNotification> items = query.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return Task.FromResult((items, query.Count));
    }

    /// <inheritdoc />
    public virtual Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Rows.Count(x => x.UserId == userId && !x.IsRead));

    /// <inheritdoc />
    public virtual Task<int> MarkAllReadAsync(Guid userId, DateTime now, CancellationToken cancellationToken = default)
    {
        var unread = Rows.Where(x => x.UserId == userId && !x.IsRead).ToList();
        unread.ForEach(x => x.MarkAsRead(now));
        return Task.FromResult(unread.Count);
    }

    /// <inheritdoc />
    public virtual Task<NotificationPreference?> GetPreferenceAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Preferences.FirstOrDefault(x => x.UserId == userId));

    /// <inheritdoc />
    public void AddPreference(NotificationPreference preference) => Preferences.Add(preference);

    /// <inheritdoc />
    public virtual Task<IReadOnlyList<Guid>> GetPendingEmailIdsAsync(int max, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(Rows.Where(x => x.EmailStatus == EmailDeliveryStatus.Pending)
            .OrderBy(x => x.CreatedAt).Select(x => x.Id).Take(max).ToList());

    /// <inheritdoc />
    public virtual Task<int> DeleteCreatedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default) =>
        Task.FromResult(Rows.RemoveAll(x => x.CreatedAt < cutoff));

    /// <inheritdoc />
    public virtual Task<IReadOnlyList<Guid>> GetPendingPushIdsAsync(int max, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>(Rows.Where(x => x.PushStatus == PushDeliveryStatus.Pending)
            .OrderBy(x => x.CreatedAt).Select(x => x.Id).Take(max).ToList());

    /// <inheritdoc />
    public virtual Task<IReadOnlyList<UserPushDevice>> GetActivePushDevicesAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<UserPushDevice>>(PushDevices.Where(x => x.UserId == userId && x.IsActive)
            .OrderByDescending(x => x.LastSeenAtUtc).ToList());

    /// <inheritdoc />
    public virtual Task<IReadOnlyList<UserPushDevice>> GetPushDevicesByUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<UserPushDevice>>(PushDevices.Where(x => x.UserId == userId)
            .OrderByDescending(x => x.LastSeenAtUtc).ToList());

    /// <inheritdoc />
    public virtual Task<UserPushDevice?> GetPushDeviceAsync(Guid deviceId, Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(PushDevices.FirstOrDefault(x => x.Id == deviceId && x.UserId == userId));

    /// <inheritdoc />
    public virtual Task<UserPushDevice?> FindPushDeviceByHashAsync(Guid userId, string tokenHash, CancellationToken cancellationToken = default) =>
        Task.FromResult(PushDevices.FirstOrDefault(x => x.UserId == userId && x.TokenHash == tokenHash));

    /// <inheritdoc />
    public void AddPushDevice(UserPushDevice device) => PushDevices.Add(device);

    /// <inheritdoc />
    public virtual Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.FromResult(1);
    }
}
