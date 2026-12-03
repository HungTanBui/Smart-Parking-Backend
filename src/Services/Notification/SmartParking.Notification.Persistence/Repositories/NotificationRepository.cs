using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SmartParking.Notification.Domain.Entities;
using SmartParking.Notification.Domain.Enums;
using SmartParking.Notification.Domain.Interfaces;
using SmartParking.Notification.Persistence.Context;

namespace SmartParking.Notification.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="INotificationRepository"/>.
/// </summary>
public class NotificationRepository : INotificationRepository
{
    // SQL Server duplicate key errors (unique index / unique constraint).
    private static readonly int[] DuplicateKeyErrors = [2601, 2627];

    private readonly NotificationDbContext _context;

    /// <summary>
    /// Creates the repository.
    /// </summary>
    /// <param name="context">Database context.</param>
    public NotificationRepository(NotificationDbContext context) => _context = context;

    /// <inheritdoc />
    public async Task<bool> TryInsertAsync(UserNotification notification, CancellationToken cancellationToken = default)
    {
        _context.Notifications.Add(notification);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sql && DuplicateKeyErrors.Contains(sql.Number))
        {
            _context.Entry(notification).State = EntityState.Detached;
            return false;
        }
    }

    /// <inheritdoc />
    public Task<UserNotification?> GetByDedupKeyAsync(Guid userId, string dedupKey, CancellationToken cancellationToken = default) =>
        _context.Notifications.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == userId && x.DedupKey == dedupKey, cancellationToken);

    /// <inheritdoc />
    public Task<UserNotification?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.Notifications.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<UserNotification?> GetForUserAsync(Guid id, Guid userId, CancellationToken cancellationToken = default) =>
        _context.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId, cancellationToken);

    /// <inheritdoc />
    public async Task<(IReadOnlyList<UserNotification> Items, int TotalCount)> GetPageAsync(
        Guid userId, bool unreadOnly, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = _context.Notifications.AsNoTracking().Where(x => x.UserId == userId);
        if (unreadOnly)
        {
            query = query.Where(x => !x.IsRead);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    /// <inheritdoc />
    public Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _context.Notifications.AsNoTracking().CountAsync(x => x.UserId == userId && !x.IsRead, cancellationToken);

    /// <inheritdoc />
    public Task<int> MarkAllReadAsync(Guid userId, DateTime now, CancellationToken cancellationToken = default) =>
        _context.Notifications
            .Where(x => x.UserId == userId && !x.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsRead, true).SetProperty(x => x.ReadAt, now), cancellationToken);

    /// <inheritdoc />
    public Task<NotificationPreference?> GetPreferenceAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _context.NotificationPreferences.FirstOrDefaultAsync(x => x.UserId == userId, cancellationToken);

    /// <inheritdoc />
    public void AddPreference(NotificationPreference preference) => _context.NotificationPreferences.Add(preference);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetPendingEmailIdsAsync(int max, CancellationToken cancellationToken = default) =>
        await _context.Notifications.AsNoTracking()
            .Where(x => x.EmailStatus == EmailDeliveryStatus.Pending)
            .OrderBy(x => x.CreatedAt)
            .Select(x => x.Id)
            .Take(max)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<int> DeleteCreatedBeforeAsync(DateTime cutoff, CancellationToken cancellationToken = default) =>
        _context.Notifications.Where(x => x.CreatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetPendingPushIdsAsync(int max, CancellationToken cancellationToken = default) =>
        await _context.Notifications.AsNoTracking()
            .Where(x => x.PushStatus == PushDeliveryStatus.Pending)
            .OrderBy(x => x.CreatedAt)
            .Select(x => x.Id)
            .Take(max)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<UserPushDevice>> GetActivePushDevicesAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await _context.UserPushDevices
            .Where(x => x.UserId == userId && x.IsActive)
            .OrderByDescending(x => x.LastSeenAtUtc)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<UserPushDevice>> GetPushDevicesByUserAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await _context.UserPushDevices.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.LastSeenAtUtc)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<UserPushDevice?> GetPushDeviceAsync(Guid deviceId, Guid userId, CancellationToken cancellationToken = default) =>
        _context.UserPushDevices.FirstOrDefaultAsync(x => x.Id == deviceId && x.UserId == userId, cancellationToken);

    /// <inheritdoc />
    public Task<UserPushDevice?> FindPushDeviceByHashAsync(Guid userId, string tokenHash, CancellationToken cancellationToken = default) =>
        _context.UserPushDevices.FirstOrDefaultAsync(x => x.UserId == userId && x.TokenHash == tokenHash, cancellationToken);

    /// <inheritdoc />
    public void AddPushDevice(UserPushDevice device) => _context.UserPushDevices.Add(device);
}

/// <summary>
/// The DbContext is the unit of work.
/// </summary>
public class UnitOfWork : IUnitOfWork
{
    private readonly NotificationDbContext _context;

    /// <summary>
    /// Creates the unit of work.
    /// </summary>
    /// <param name="context">Database context.</param>
    public UnitOfWork(NotificationDbContext context) => _context = context;

    /// <inheritdoc />
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => _context.SaveChangesAsync(cancellationToken);
}
