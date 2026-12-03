using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Shared.Infrastructure.Auditing;

public sealed class AuditTrail<TContext>(
    TContext db,
    IAuditContext context,
    IServiceScopeFactory scopes,
    ILogger<AuditTrail<TContext>> logger) : IAuditTrail
    where TContext : DbContext
{
    public void Record(AuditEntry entry) =>
        db.Set<AuditLog>().Add(AuditLog.Create(entry, context, DateTime.UtcNow));

    public async Task WriteNowAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        // Build the row first: the request-scoped context is not available inside the new scope.
        var row = AuditLog.Create(entry, context, DateTime.UtcNow);
        try
        {
            using var scope = scopes.CreateScope();
            var separate = scope.ServiceProvider.GetRequiredService<TContext>();
            separate.Set<AuditLog>().Add(row);
            await separate.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Best-effort audit write failed for {Module}/{Action}", entry.Module, entry.Action);
        }
    }
}

public sealed class AuditLogReader<TContext>(TContext db) : IAuditLogReader where TContext : DbContext
{
    public async Task<AuditLogPage> QueryAsync(AuditLogFilter filter, CancellationToken cancellationToken = default)
    {
        var f = filter.Normalize(DateTime.UtcNow);
        var q = Filtered(f);
        if (f.BeforeId.HasValue) q = q.Where(x => x.Id < f.BeforeId);

        var rows = await q.OrderByDescending(x => x.Id)
            .Take(f.PageSize + 1)
            .Select(x => new AuditLogDto(x.Id, x.OccurredAtUtc, x.ActorUserId, x.ActorRole, x.LotId, x.Module,
                x.Action, x.EntityType, x.EntityId, x.Outcome.ToString(), x.ErrorCode, x.Reason, x.IpAddress,
                x.UserAgent, x.CorrelationId, null))
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > f.PageSize;
        if (hasMore) rows.RemoveAt(rows.Count - 1);
        return new AuditLogPage(rows, hasMore ? rows[^1].Id : null);
    }

    public async Task<AuditLogSummary> SummarizeAsync(AuditLogFilter filter, CancellationToken cancellationToken = default)
    {
        var f = filter.Normalize(DateTime.UtcNow);
        var groups = await Filtered(f)
            .GroupBy(x => new { x.Action, x.Outcome })
            .Select(g => new { g.Key.Action, g.Key.Outcome, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var items = groups
            .Select(g => new AuditActionCount(g.Action, g.Outcome.ToString(), g.Count))
            .OrderBy(x => x.Action, StringComparer.Ordinal).ThenBy(x => x.Outcome, StringComparer.Ordinal)
            .ToList();
        return new AuditLogSummary(f.FromUtc!.Value, f.ToUtc!.Value, items.Sum(x => x.Count), items);
    }

    private IQueryable<AuditLog> Filtered(AuditLogFilter f)
    {
        var q = db.Set<AuditLog>().AsNoTracking()
            .Where(x => x.OccurredAtUtc >= f.FromUtc && x.OccurredAtUtc <= f.ToUtc);

        if (f.LotId.HasValue) q = q.Where(x => x.LotId == f.LotId);
        if (f.ActorUserId.HasValue) q = q.Where(x => x.ActorUserId == f.ActorUserId);
        if (!string.IsNullOrWhiteSpace(f.Action)) q = q.Where(x => x.Action == f.Action);
        if (!string.IsNullOrWhiteSpace(f.ActionPrefix)) q = q.Where(x => x.Action.StartsWith(f.ActionPrefix));
        if (!string.IsNullOrWhiteSpace(f.ActionSuffix)) q = q.Where(x => x.Action.EndsWith(f.ActionSuffix));
        if (!string.IsNullOrWhiteSpace(f.EntityType)) q = q.Where(x => x.EntityType == f.EntityType);
        if (!string.IsNullOrWhiteSpace(f.EntityId)) q = q.Where(x => x.EntityId == f.EntityId);
        if (f.Outcome.HasValue) q = q.Where(x => x.Outcome == f.Outcome);
        return q;
    }

    public Task<AuditLogDto?> GetAsync(long id, CancellationToken cancellationToken = default) =>
        db.Set<AuditLog>().AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new AuditLogDto(x.Id, x.OccurredAtUtc, x.ActorUserId, x.ActorRole, x.LotId, x.Module,
                x.Action, x.EntityType, x.EntityId, x.Outcome.ToString(), x.ErrorCode, x.Reason, x.IpAddress,
                x.UserAgent, x.CorrelationId, x.Changes))
            .FirstOrDefaultAsync(cancellationToken);
}
