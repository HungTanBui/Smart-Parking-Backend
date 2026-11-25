using Microsoft.EntityFrameworkCore;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Persistence.Context;

namespace SmartParking.Session.Persistence.Repositories;

/// <summary>
/// Repository for persisting and querying <see cref="CheckoutSyncTask"/> outbox entries.
/// </summary>
public class CheckoutSyncTaskRepository : ICheckoutSyncTaskRepository
{
    private readonly SessionDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="CheckoutSyncTaskRepository"/>.
    /// </summary>
    /// <param name="context">Session database context.</param>
    public CheckoutSyncTaskRepository(SessionDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task AddAsync(CheckoutSyncTask task, CancellationToken cancellationToken = default)
    {
        await _context.CheckoutSyncTasks.AddAsync(task, cancellationToken);
    }

    /// <inheritdoc />
    public Task UpdateAsync(CheckoutSyncTask task, CancellationToken cancellationToken = default)
    {
        _context.CheckoutSyncTasks.Update(task);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CheckoutSyncTask>> GetDueTasksAsync(DateTime utcNow, int limit = 25, CancellationToken cancellationToken = default)
    {
        return await _context.CheckoutSyncTasks
            .Where(x => x.CompletedAtUtc == null && x.NextRetryAtUtc <= utcNow)
            .OrderBy(x => x.NextRetryAtUtc)
            .ThenBy(x => x.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<CheckoutSyncTask?> GetBySessionIdAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        return await _context.CheckoutSyncTasks
            .FirstOrDefaultAsync(x => x.SessionId == sessionId, cancellationToken);
    }
}
