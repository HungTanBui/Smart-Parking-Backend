using SmartParking.Notification.Domain.Entities;

namespace SmartParking.Notification.Domain.Interfaces;

/// <summary>
/// Notifications and preferences. Every user-facing read is scoped by user id.
/// </summary>
public interface INotificationRepository
{
    /// <summary>
    /// Inserts a notification and saves at once. Returns false, saving nothing, when (UserId, DedupKey) already exists.
    /// </summary>
    /// <param name="notification">The new notification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when inserted.</returns>
    Task<bool> TryInsertAsync(UserNotification notification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a notification by its dedup key (read-only).
    /// </summary>
    /// <param name="userId">Owner.</param>
    /// <param name="dedupKey">Dedup key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The notification or null.</returns>
    Task<UserNotification?> GetByDedupKeyAsync(Guid userId, string dedupKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a tracked notification by id, regardless of owner (internal use only).
    /// </summary>
    /// <param name="id">Notification id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The notification or null.</returns>
    Task<UserNotification?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a tracked notification only if it belongs to the user.
    /// </summary>
    /// <param name="id">Notification id.</param>
    /// <param name="userId">Owner.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The notification or null.</returns>
    Task<UserNotification?> GetForUserAsync(Guid id, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pages the user's notifications, newest first (read-only).
    /// </summary>
    /// <param name="userId">Owner.</param>
    /// <param name="unreadOnly">Only unread ones.</param>
    /// <param name="page">1-based page.</param>
    /// <param name="pageSize">Page size.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The page and the total count.</returns>
    Task<(IReadOnlyList<UserNotification> Items, int TotalCount)> GetPageAsync(
        Guid userId, bool unreadOnly, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts the user's unread notifications.
    /// </summary>
    /// <param name="userId">Owner.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Unread count.</returns>
    Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks every unread notification of the user read, directly in the database.
    /// </summary>
    /// <param name="userId">Owner.</param>
    /// <param name="now">Read time (UTC).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Rows updated.</returns>
    Task<int> MarkAllReadAsync(Guid userId, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the user's tracked preference row, or null when the user never changed it.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The preference or null.</returns>
    Task<NotificationPreference?> GetPreferenceAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a preference row (saved by the unit of work).
    /// </summary>
    /// <param name="preference">The preference.</param>
    void AddPreference(NotificationPreference preference);

    /// <summary>
    /// Ids of notifications whose email is still Pending, oldest first.
    /// </summary>
    /// <param name="max">Upper bound on the number of ids.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>At most <paramref name="max"/> ids.</returns>
    Task<IReadOnlyList<Guid>> GetPendingEmailIdsAsync(int max, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes every notification created strictly before the cutoff, directly in the database.
    /// </summary>
    /// <param name="cutoff">Cutoff (UTC).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Rows deleted.</returns>
    Task<int> DeleteCreatedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ids of notifications whose external push is still Pending, oldest first.
    /// </summary>
    /// <param name="max">Upper bound on the number of ids.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>At most <paramref name="max"/> ids.</returns>
    Task<IReadOnlyList<Guid>> GetPendingPushIdsAsync(int max, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets all active tracked push devices belonging to the user.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Active push devices ordered by most recently seen.</returns>
    Task<IReadOnlyList<UserPushDevice>> GetActivePushDevicesAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets all push devices (active and inactive) belonging to the user.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>All push devices for the user.</returns>
    Task<IReadOnlyList<UserPushDevice>> GetPushDevicesByUserAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a tracked push device only if it belongs to the user.
    /// </summary>
    /// <param name="deviceId">Device identifier.</param>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The push device or null.</returns>
    Task<UserPushDevice?> GetPushDeviceAsync(Guid deviceId, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a tracked push device for the user by its SHA-256 token hash.
    /// </summary>
    /// <param name="userId">Owner user identifier.</param>
    /// <param name="tokenHash">Lowercase SHA-256 hex digest of the endpoint or token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The push device or null.</returns>
    Task<UserPushDevice?> FindPushDeviceByHashAsync(Guid userId, string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a push device registration (saved by the unit of work).
    /// </summary>
    /// <param name="device">The push device entity.</param>
    void AddPushDevice(UserPushDevice device);
}

/// <summary>
/// Commits the changes of one use case.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Saves all tracked changes.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of state entries written.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
