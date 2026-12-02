using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Shared.Infrastructure.Auditing;

/// <summary>
/// One entity type whose status changes must always leave an audit row.
/// </summary>
public sealed class StatusAuditRule
{
    /// <summary>
    /// Creates the rule for one entity type.
    /// </summary>
    /// <param name="module">Audit module.</param>
    /// <param name="action">Audit action code.</param>
    /// <param name="entityType">Entity type name written on each row.</param>
    /// <param name="statusProperty">Name of the mapped status property.</param>
    /// <param name="entityId">Reads the entity identifier.</param>
    /// <param name="lotId">Reads the parking lot, if any.</param>
    /// <param name="details">Reads extra non-sensitive fields.</param>
    internal StatusAuditRule(
        string module,
        string action,
        string entityType,
        string statusProperty,
        Func<object, string> entityId,
        Func<object, Guid?> lotId,
        Func<object, object?> details)
    {
        Module = module;
        Action = action;
        EntityType = entityType;
        StatusProperty = statusProperty;
        EntityId = entityId;
        LotId = lotId;
        Details = details;
    }

    /// <summary>Audit module (see <see cref="AuditModules"/>).</summary>
    public string Module { get; }
    /// <summary>Audit action code written on each row.</summary>
    public string Action { get; }
    /// <summary>Entity type name written on each row.</summary>
    public string EntityType { get; }
    /// <summary>Name of the mapped status property.</summary>
    public string StatusProperty { get; }
    internal Func<object, string> EntityId { get; }
    internal Func<object, Guid?> LotId { get; }
    internal Func<object, object?> Details { get; }
}

/// <summary>
/// The entity types a service wants audited on every status change.
/// </summary>
public sealed class StatusAuditRules
{
    private readonly Dictionary<Type, StatusAuditRule> _rules = new();

    /// <summary>
    /// Audits every insert of <typeparamref name="TEntity"/> and every change of its status property.
    /// </summary>
    /// <param name="module">Audit module (see <see cref="AuditModules"/>).</param>
    /// <param name="action">Audit action code written on each row.</param>
    /// <param name="entityId">Reads the entity identifier.</param>
    /// <param name="lotId">Reads the parking lot, so managers see the row; null keeps it admin-only.</param>
    /// <param name="details">Extra non-sensitive fields stored next to the new status.</param>
    /// <param name="statusProperty">Name of the mapped status property.</param>
    /// <typeparam name="TEntity">Audited entity type.</typeparam>
    /// <returns>The same rule set, for chaining.</returns>
    public StatusAuditRules Track<TEntity>(
        string module,
        string action,
        Func<TEntity, string> entityId,
        Func<TEntity, Guid?> lotId,
        Func<TEntity, object?>? details = null,
        string statusProperty = "Status")
        where TEntity : class
    {
        _rules[typeof(TEntity)] = new StatusAuditRule(
            module,
            action,
            typeof(TEntity).Name,
            statusProperty,
            e => entityId((TEntity)e),
            e => lotId((TEntity)e),
            e => details?.Invoke((TEntity)e));
        return this;
    }

    /// <summary>
    /// Finds the rule of an entity type.
    /// </summary>
    /// <param name="clrType">CLR type of the tracked entity.</param>
    /// <param name="rule">The rule, when one exists.</param>
    /// <returns>True when the type is audited.</returns>
    public bool TryGet(Type clrType, out StatusAuditRule rule) => _rules.TryGetValue(clrType, out rule!);

    /// <summary>Number of audited entity types.</summary>
    public int Count => _rules.Count;
}

/// <summary>
/// Adds an audit row inside the same SaveChanges whenever a tracked entity is created or its status changes,
/// so no code path (handler, webhook, background worker) can change a status without leaving a trace.
/// </summary>
public sealed class StatusAuditInterceptor : SaveChangesInterceptor
{
    private readonly StatusAuditRules rules;
    private readonly IAuditContext context;
    private readonly Func<EntityEntry, string, CancellationToken, ValueTask<object?>>? storedValue;

    /// <summary>
    /// Creates the interceptor; previous statuses of detached updates are read from the database.
    /// </summary>
    /// <param name="rules">Audited entity types.</param>
    /// <param name="context">Who is acting.</param>
    public StatusAuditInterceptor(StatusAuditRules rules, IAuditContext context)
    {
        this.rules = rules;
        this.context = context;
    }

    /// <summary>
    /// Creates the interceptor with a replaceable reader of stored values.
    /// </summary>
    /// <param name="rules">Audited entity types.</param>
    /// <param name="context">Who is acting.</param>
    /// <param name="storedValue">Reads the value currently in the database (replaceable in tests).</param>
    public StatusAuditInterceptor(
        StatusAuditRules rules,
        IAuditContext context,
        Func<EntityEntry, string, CancellationToken, ValueTask<object?>> storedValue)
    {
        this.rules = rules;
        this.context = context;
        this.storedValue = storedValue;
    }

    // Execution strategies replay SaveChanges after a transient failure; remembering what was already queued
    // keeps a retried save from writing the same transition twice.
    private readonly Dictionary<object, string?> _queued = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Adds the audit rows of the pending status changes before the save runs.
    /// </summary>
    /// <param name="eventData">Save event data.</param>
    /// <param name="result">Current interception result.</param>
    /// <returns>The interception result.</returns>
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } db)
            Queue(db, Collect(db));
        return base.SavingChanges(eventData, result);
    }

    /// <summary>
    /// Adds the audit rows of the pending status changes before the save runs.
    /// </summary>
    /// <param name="eventData">Save event data.</param>
    /// <param name="result">Current interception result.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The interception result.</returns>
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } db)
            Queue(db, await CollectAsync(db, cancellationToken));
        return await base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    // Audit rows added to the context by the save in progress; taken back out if that save fails.
    private readonly List<AuditLog> _pending = new();

    /// <summary>
    /// Forgets the rows of the save that just succeeded.
    /// </summary>
    /// <param name="eventData">Save event data.</param>
    /// <param name="result">Number of rows written.</param>
    /// <returns>The number of rows written.</returns>
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        _queued.Clear();
        _pending.Clear();
        return base.SavedChanges(eventData, result);
    }

    /// <summary>
    /// Forgets the rows of the save that just succeeded.
    /// </summary>
    /// <param name="eventData">Save event data.</param>
    /// <param name="result">Number of rows written.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of rows written.</returns>
    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        _queued.Clear();
        _pending.Clear();
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    /// <summary>
    /// Takes the audit rows of a failed save back out of the context.
    /// </summary>
    /// <param name="eventData">Failure event data.</param>
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        Discard(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    /// <summary>
    /// Takes the audit rows of a failed save back out of the context.
    /// </summary>
    /// <param name="eventData">Failure event data.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The completed task.</returns>
    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    /// <summary>
    /// Detaches the audit rows of a failed save: a handler that catches the error and saves other work later must not
    /// record a status change that was never stored. A retried save collects the still-pending changes again.
    /// </summary>
    /// <param name="db">Context whose save failed.</param>
    private void Discard(DbContext? db)
    {
        if (db is not null)
        {
            foreach (var row in _pending)
            {
                var entry = db.Entry(row);
                if (entry.State == EntityState.Added)
                    entry.State = EntityState.Detached;
            }
        }

        _pending.Clear();
        _queued.Clear();
    }

    /// <summary>
    /// Builds the audit rows for the pending changes of <paramref name="db"/> without saving them.
    /// </summary>
    /// <param name="db">Context with pending changes.</param>
    /// <returns>One row per new entity or status change.</returns>
    public IReadOnlyList<AuditLog> Collect(DbContext db) =>
        CollectCoreAsync(db, async: false, CancellationToken.None).AsTask().GetAwaiter().GetResult();

    /// <summary>
    /// Builds the audit rows for the pending changes of <paramref name="db"/> without saving them.
    /// </summary>
    /// <param name="db">Context with pending changes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>One row per new entity or status change.</returns>
    public ValueTask<IReadOnlyList<AuditLog>> CollectAsync(DbContext db, CancellationToken cancellationToken = default) =>
        CollectCoreAsync(db, async: true, cancellationToken);

    /// <summary>
    /// Compares each audited entry's status with its previous value and builds the rows.
    /// </summary>
    /// <param name="db">Context with pending changes.</param>
    /// <param name="async">Whether database reads may run asynchronously.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>One row per new entity or status change.</returns>
    private async ValueTask<IReadOnlyList<AuditLog>> CollectCoreAsync(DbContext db, bool async, CancellationToken cancellationToken)
    {
        // SavingChanges runs before EF's own change detection, so status edits on tracked entities
        // would still look Unchanged here.
        if (db.ChangeTracker.AutoDetectChangesEnabled)
            db.ChangeTracker.DetectChanges();

        var now = DateTime.UtcNow;
        var rows = new List<AuditLog>();
        foreach (var entry in db.ChangeTracker.Entries().ToList())
        {
            if (!rules.TryGet(entry.Metadata.ClrType, out var rule))
                continue;

            string? from;
            string? to;
            if (entry.State == EntityState.Added)
            {
                from = null;
                to = entry.Property(rule.StatusProperty).CurrentValue?.ToString();
            }
            else if (entry.State == EntityState.Modified)
            {
                var status = entry.Property(rule.StatusProperty);
                from = status.OriginalValue?.ToString();
                to = status.CurrentValue?.ToString();
                if (!status.IsModified)
                    continue;
                if (string.Equals(from, to, StringComparison.Ordinal))
                {
                    // DbSet.Update on an entity read with AsNoTracking marks every column modified with no
                    // original values, so the previous status has to come from the row itself.
                    if (!LooksAttachedByUpdate(entry))
                        continue;
                    from = (storedValue is not null
                        ? await storedValue(entry, rule.StatusProperty, cancellationToken)
                        : async
                            ? (await entry.GetDatabaseValuesAsync(cancellationToken))?[rule.StatusProperty]
                            : entry.GetDatabaseValues()?[rule.StatusProperty])?.ToString();
                    if (from is null || string.Equals(from, to, StringComparison.Ordinal))
                        continue;
                }
            }
            else
            {
                continue;
            }

            if (_queued.TryGetValue(entry.Entity, out var already) && string.Equals(already, to, StringComparison.Ordinal))
                continue;
            _queued[entry.Entity] = to;

            var auditEntry = new AuditEntry(rule.Module, rule.Action, rule.EntityType, rule.EntityId(entry.Entity))
            {
                LotId = rule.LotId(entry.Entity),
                Before = from is null ? null : new { status = from },
                After = new { status = to, details = rule.Details(entry.Entity) }
            };
            rows.Add(AuditLog.Create(auditEntry, context, now));
        }

        return rows;
    }

    /// <summary>
    /// Adds the collected rows to the context so they are written by the same save.
    /// </summary>
    /// <param name="db">Context being saved.</param>
    /// <param name="rows">Audit rows built for its pending changes.</param>
    private void Queue(DbContext db, IReadOnlyList<AuditLog> rows)
    {
        if (rows.Count == 0)
            return;
        db.Set<AuditLog>().AddRange(rows);
        _pending.AddRange(rows);
    }

    /// <summary>
    /// Tells whether the entry was attached with DbSet.Update (every non-key column marked modified).
    /// </summary>
    /// <param name="entry">Tracked entry.</param>
    /// <returns>True when every non-key property is modified.</returns>
    private static bool LooksAttachedByUpdate(EntityEntry entry) =>
        entry.Properties.Where(p => !p.Metadata.IsPrimaryKey()).All(p => p.IsModified);

}

public static class StatusAuditServiceCollectionExtensions
{
    /// <summary>
    /// Registers the status audit rules of this service; pair with
    /// <see cref="UseStatusAudit"/> inside <c>AddDbContext</c>.
    /// </summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configure">Declares the audited entity types.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddStatusAudit(this IServiceCollection services, Action<StatusAuditRules> configure)
    {
        var rules = new StatusAuditRules();
        configure(rules);
        services.AddSingleton(rules);
        services.AddScoped<StatusAuditInterceptor>();
        return services;
    }

    /// <summary>
    /// Attaches the status audit interceptor when the audit context is registered (API hosts);
    /// design-time tools and bare test hosts run without it.
    /// </summary>
    /// <param name="options">DbContext options being built.</param>
    /// <param name="services">Scoped service provider of the context.</param>
    /// <returns>The same options builder.</returns>
    public static DbContextOptionsBuilder UseStatusAudit(this DbContextOptionsBuilder options, IServiceProvider services)
    {
        if (services.GetService<IAuditContext>() is not null && services.GetService<StatusAuditInterceptor>() is { } interceptor)
            options.AddInterceptors(interceptor);
        return options;
    }
}
